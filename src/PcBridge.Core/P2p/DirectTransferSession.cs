namespace PcBridge.Core.P2p;

public enum DirectTransferState
{
    Offered,
    Accepted,
    Receiving,
    Verifying,
    Completed,
    Rejected,
    Cancelled,
    Failed
}

public sealed class DirectTransferSession
{
    public const int ChunkSize = 64 * 1024;
    public const int AckInterval = 4 * 1024 * 1024;

    private long _nextSequence;
    private TransferChunkHeader? _pendingChunk;

    private DirectTransferSession(TransferOffer offer)
    {
        Offer = offer;
        Id = offer.TransferId;
        State = DirectTransferState.Offered;
    }

    public Guid Id { get; }
    public TransferOffer Offer { get; }
    public DirectTransferState State { get; private set; }
    public long ConfirmedOffset { get; private set; }

    public static DirectTransferSession CreateIncoming(TransferOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.Manifest.TotalBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(offer), "전송 크기는 음수일 수 없습니다.");
        return new DirectTransferSession(offer);
    }

    public void Accept()
    {
        if (State != DirectTransferState.Offered)
            throw new InvalidOperationException("대기 중인 요청만 수락할 수 있습니다.");
        State = DirectTransferState.Accepted;
        if (Offer.Manifest.TotalBytes == 0) State = DirectTransferState.Verifying;
    }

    public void Reject()
    {
        if (State != DirectTransferState.Offered)
            throw new InvalidOperationException("대기 중인 요청만 거절할 수 있습니다.");
        State = DirectTransferState.Rejected;
    }

    public void Cancel()
    {
        if (IsTerminal(State)) return;
        State = DirectTransferState.Cancelled;
        _pendingChunk = null;
    }

    public string? AcceptChunk(TransferChunkHeader chunk)
    {
        if (IsTerminal(State)) return "종료된 전송에는 데이터를 받을 수 없습니다.";
        if (State == DirectTransferState.Offered) return "파일 수락 전에는 데이터를 받을 수 없습니다.";
        if (State is not DirectTransferState.Accepted and not DirectTransferState.Receiving)
            return "현재 전송 상태에서는 데이터를 받을 수 없습니다.";
        if (chunk.TransferId != Id) return "전송 ID가 일치하지 않습니다.";
        if (_pendingChunk is not null) return "이전 파일 청크가 아직 디스크에 기록되지 않았습니다.";
        if (chunk.Sequence != _nextSequence) return "파일 청크 순서가 일치하지 않습니다.";
        if (chunk.Offset != ConfirmedOffset) return "파일 청크 위치가 일치하지 않습니다.";
        if (chunk.Length is <= 0 or > ChunkSize) return "파일 청크 크기는 64 KiB를 넘을 수 없습니다.";
        if (chunk.Offset > Offer.Manifest.TotalBytes - chunk.Length)
            return "파일 청크가 전체 전송 크기를 벗어났습니다.";

        _pendingChunk = chunk;
        State = DirectTransferState.Receiving;
        return null;
    }

    public void RecordDiskWrite(long newOffset)
    {
        if (_pendingChunk is null)
            throw new InvalidOperationException("디스크에 기록할 파일 청크가 없습니다.");
        if (newOffset != _pendingChunk.Offset + _pendingChunk.Length)
            throw new InvalidDataException("디스크 기록 위치가 청크 끝과 일치하지 않습니다.");

        ConfirmedOffset = newOffset;
        _nextSequence++;
        _pendingChunk = null;
        State = ConfirmedOffset == Offer.Manifest.TotalBytes
            ? DirectTransferState.Verifying
            : DirectTransferState.Receiving;
    }

    public TransferResume CreateResume() => new(Id, ConfirmedOffset);

    public void ResumeFrom(long offset)
    {
        if (State != DirectTransferState.Accepted)
            throw new InvalidOperationException("수락된 전송만 이어받을 수 있습니다.");
        if (offset < 0 || offset > Offer.Manifest.TotalBytes)
            throw new ArgumentOutOfRangeException(nameof(offset), "이어받을 위치가 파일 범위를 벗어났습니다.");
        if (offset != Offer.Manifest.TotalBytes && offset % ChunkSize != 0)
            throw new InvalidDataException("이어받을 위치가 파일 청크 경계와 일치하지 않습니다.");

        ConfirmedOffset = offset;
        _nextSequence = offset / ChunkSize;
        State = offset == Offer.Manifest.TotalBytes
            ? DirectTransferState.Verifying
            : DirectTransferState.Accepted;
    }

    public void Complete()
    {
        if (State != DirectTransferState.Verifying)
            throw new InvalidOperationException("검증 중인 전송만 완료할 수 있습니다.");
        State = DirectTransferState.Completed;
    }

    public void Fail()
    {
        if (!IsTerminal(State)) State = DirectTransferState.Failed;
    }

    private static bool IsTerminal(DirectTransferState state) => state is
        DirectTransferState.Completed or
        DirectTransferState.Rejected or
        DirectTransferState.Cancelled or
        DirectTransferState.Failed;
}
