using PcBridge.Core.Contracts;
using PcBridge.Core.P2p;

namespace PcBridge.Core.Tests;

public sealed class P2pTransferProtocolTests
{
    [Fact]
    public void Offer_rejects_a_manifest_with_more_than_100000_files()
    {
        var offer = Offer(131_072) with
        {
            Manifest = new TransferManifestDto(
                "자료.zip",
                131_072,
                new string('A', 64),
                Enumerable.Repeat(new TransferFileDto("자료.txt", 1), 100_001).ToArray())
        };

        Assert.Throws<InvalidDataException>(() => P2pProtocolLimits.ValidateOffer(offer));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234")]
    [InlineData("GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    public void Offer_rejects_an_invalid_sha256(string sha256)
    {
        var offer = Offer(131_072) with
        {
            Manifest = Offer(131_072).Manifest with { Sha256 = sha256 }
        };

        Assert.Throws<InvalidDataException>(() => P2pProtocolLimits.ValidateOffer(offer));
    }

    [Fact]
    public void Control_message_rejects_json_over_one_mibibyte()
    {
        var payload = new string('x', 1024 * 1024 + 1);

        Assert.Throws<InvalidDataException>(() =>
            P2pProtocolLimits.ValidateControlMessage("transfer-offer", payload));
    }

    [Fact]
    public void Cancellation_reason_rejects_more_than_1024_characters()
    {
        Assert.Throws<InvalidDataException>(() =>
            P2pProtocolLimits.ValidateCancellationReason(new string('x', 1025)));
    }

    [Fact]
    public void Valid_offer_passes_protocol_limits()
    {
        P2pProtocolLimits.ValidateOffer(Offer(131_072));
    }

    [Fact]
    public void Zero_byte_file_offer_is_valid()
    {
        var offer = Offer(0) with
        {
            Manifest = new TransferManifestDto(
                "empty.txt",
                0,
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([])),
                [new TransferFileDto("empty.txt", 0)])
        };

        P2pProtocolLimits.ValidateOffer(offer);
    }

    [Fact]
    public void Chunk_before_receiver_acceptance_is_rejected()
    {
        var session = DirectTransferSession.CreateIncoming(Offer(131_072));

        var error = session.AcceptChunk(new TransferChunkHeader(session.Id, 0, 0, 65_536));

        Assert.Equal("파일 수락 전에는 데이터를 받을 수 없습니다.", error);
        Assert.Equal(DirectTransferState.Offered, session.State);
    }

    [Fact]
    public void Resume_uses_last_disk_confirmed_offset()
    {
        var session = DirectTransferSession.CreateIncoming(Offer(8 * 1024 * 1024));
        session.Accept();
        Assert.Null(session.AcceptChunk(new TransferChunkHeader(session.Id, 0, 0, 65_536)));

        session.RecordDiskWrite(65_536);

        Assert.Equal(65_536, session.CreateResume().Offset);
    }

    [Fact]
    public void Zero_byte_transfer_follows_the_same_accept_then_resume_state_machine()
    {
        var session = DirectTransferSession.CreateIncoming(Offer(0));

        session.Accept();
        Assert.Equal(DirectTransferState.Accepted, session.State);

        session.ResumeFrom(0);
        Assert.Equal(DirectTransferState.Verifying, session.State);
    }

    [Fact]
    public void Out_of_order_or_oversized_chunks_are_rejected_without_advancing_offset()
    {
        var session = DirectTransferSession.CreateIncoming(Offer(131_072));
        session.Accept();

        Assert.Equal("파일 청크 순서가 일치하지 않습니다.",
            session.AcceptChunk(new TransferChunkHeader(session.Id, 1, 0, 65_536)));
        Assert.Equal("파일 청크 크기는 64 KiB를 넘을 수 없습니다.",
            session.AcceptChunk(new TransferChunkHeader(session.Id, 0, 0, 65_537)));
        Assert.Equal(0, session.ConfirmedOffset);
    }

    [Fact]
    public void Disk_write_must_match_the_pending_chunk_end()
    {
        var session = DirectTransferSession.CreateIncoming(Offer(131_072));
        session.Accept();
        Assert.Null(session.AcceptChunk(new TransferChunkHeader(session.Id, 0, 0, 65_536)));

        var error = Assert.Throws<InvalidDataException>(() => session.RecordDiskWrite(65_535));

        Assert.Equal("디스크 기록 위치가 청크 끝과 일치하지 않습니다.", error.Message);
        Assert.Equal(0, session.ConfirmedOffset);
    }

    [Fact]
    public void Rejected_and_cancelled_sessions_never_accept_chunks()
    {
        var rejected = DirectTransferSession.CreateIncoming(Offer(1));
        rejected.Reject();
        var cancelled = DirectTransferSession.CreateIncoming(Offer(1));
        cancelled.Accept();
        cancelled.Cancel();

        Assert.Equal("종료된 전송에는 데이터를 받을 수 없습니다.",
            rejected.AcceptChunk(new TransferChunkHeader(rejected.Id, 0, 0, 1)));
        Assert.Equal("종료된 전송에는 데이터를 받을 수 없습니다.",
            cancelled.AcceptChunk(new TransferChunkHeader(cancelled.Id, 0, 0, 1)));
    }

    private static TransferOffer Offer(long totalBytes)
    {
        var transferId = Guid.Parse("4507e6ae-888d-44c0-a583-dad6cba42730");
        return new TransferOffer(
            transferId,
            Guid.Parse("ca5a67d2-bfb4-47c4-8798-5ec3ddff5965"),
            "집 PC",
            "HOME-PC",
            new TransferManifestDto("자료.zip", totalBytes, new string('A', 64),
                [new TransferFileDto("자료.txt", totalBytes)]),
            DateTimeOffset.Parse("2026-08-21T12:00:00Z"));
    }
}
