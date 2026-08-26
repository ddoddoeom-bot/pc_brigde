using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PcBridge.Core.Contracts;

namespace PcBridge.Server.Tests;

public sealed class ApiFlowTests
{
    [Fact]
    public async Task Pair_accept_upload_download_complete_and_history_runs_end_to_end()
    {
        await using var factory = new BridgeServerFactory();
        var client = factory.CreateClient();
        var home = TestDevice.Create("집 USB", "HOME-PC");
        var academy = TestDevice.Create("학원 USB", "ACADEMY-PC");
        await RegisterAsync(client, home);
        await RegisterAsync(client, academy);
        await PairAsync(client, home, academy);

        var bytes = "hello"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var createdResponse = await SendAsync(client, home, HttpMethod.Post, "/api/transfers", new CreateTransferRequest(
            [academy.Id],
            new TransferManifestDto("hello.txt", bytes.Length, hash, [new TransferFileDto("hello.txt", bytes.Length)])));
        createdResponse.EnsureSuccessStatusCode();
        var transfer = await createdResponse.Content.ReadFromJsonAsync<TransferDto>() ?? throw new InvalidOperationException();

        var earlyUpload = await SendBytesAsync(client, home, $"/api/transfers/{transfer.Id}/content?offset=0", bytes);
        Assert.Equal(HttpStatusCode.Conflict, earlyUpload.StatusCode);

        var accepted = await SendAsync(client, academy, HttpMethod.Post, $"/api/transfers/{transfer.Id}/respond", new RespondTransferRequest(true));
        accepted.EnsureSuccessStatusCode();
        var upload = await SendBytesAsync(client, home, $"/api/transfers/{transfer.Id}/content?offset=0", bytes);
        upload.EnsureSuccessStatusCode();

        var download = await SendAsync(client, academy, HttpMethod.Get, $"/api/transfers/{transfer.Id}/content?offset=0");
        Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        var complete = await SendAsync(client, academy, HttpMethod.Post, $"/api/transfers/{transfer.Id}/complete", new CompleteTransferRequest(hash));
        complete.EnsureSuccessStatusCode();

        var historyResponse = await SendAsync(client, home, HttpMethod.Get, "/api/history");
        var history = await historyResponse.Content.ReadFromJsonAsync<List<TransferDto>>() ?? [];
        Assert.Single(history);
        Assert.Equal("Completed", history[0].Deliveries.Single().Status);
    }

    [Fact]
    public async Task Receive_only_is_enforced_by_the_server_after_pairing()
    {
        await using var factory = new BridgeServerFactory();
        var client = factory.CreateClient();
        var home = TestDevice.Create("집 USB", "HOME-PC", receiveOnly: true);
        var academy = TestDevice.Create("학원 USB", "ACADEMY-PC");
        await RegisterAsync(client, home);
        await RegisterAsync(client, academy);
        await PairAsync(client, home, academy);

        var response = await SendAsync(client, home, HttpMethod.Post, "/api/transfers", new CreateTransferRequest(
            [academy.Id],
            new TransferManifestDto("blocked.txt", 1, new string('A', 64), [new TransferFileDto("blocked.txt", 1)])));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Cancelling_a_ready_delivery_deletes_the_terminal_payload()
    {
        await using var factory = new BridgeServerFactory();
        var client = factory.CreateClient();
        var home = TestDevice.Create("집 USB", "HOME-PC");
        var academy = TestDevice.Create("학원 USB", "ACADEMY-PC");
        await RegisterAsync(client, home);
        await RegisterAsync(client, academy);
        await PairAsync(client, home, academy);
        var (transfer, bytes) = await CreateAcceptedTransferAsync(client, home, academy);

        var upload = await SendBytesAsync(client, home, $"/api/transfers/{transfer.Id}/content?offset=0", bytes);
        upload.EnsureSuccessStatusCode();
        Assert.True(File.Exists(factory.PayloadPath(transfer.Id)));

        var cancelled = await SendAsync(client, academy, HttpMethod.Post, $"/api/transfers/{transfer.Id}/cancel");

        cancelled.EnsureSuccessStatusCode();
        var result = await cancelled.Content.ReadFromJsonAsync<TransferDto>() ?? throw new InvalidOperationException();
        Assert.Equal("Cancelled", result.Deliveries.Single().Status);
        Assert.False(File.Exists(factory.PayloadPath(transfer.Id)));
    }

    [Fact]
    public async Task Delete_all_history_also_removes_in_flight_payloads()
    {
        await using var factory = new BridgeServerFactory();
        var client = factory.CreateClient();
        var home = TestDevice.Create("집 USB", "HOME-PC");
        var academy = TestDevice.Create("학원 USB", "ACADEMY-PC");
        await RegisterAsync(client, home);
        await RegisterAsync(client, academy);
        await PairAsync(client, home, academy);
        var (transfer, bytes) = await CreateAcceptedTransferAsync(client, home, academy);
        var upload = await SendBytesAsync(client, home, $"/api/transfers/{transfer.Id}/content?offset=0", bytes);
        upload.EnsureSuccessStatusCode();
        Assert.True(File.Exists(factory.PayloadPath(transfer.Id)));

        var deleted = await SendAsync(client, home, HttpMethod.Post, "/api/history/delete", new DeleteHistoryRequest(null));

        deleted.EnsureSuccessStatusCode();
        Assert.False(File.Exists(factory.PayloadPath(transfer.Id)));
    }

    [Fact]
    public async Task Upload_rejects_a_body_without_a_declared_length()
    {
        await using var factory = new BridgeServerFactory();
        var client = factory.CreateClient();
        var home = TestDevice.Create("집 USB", "HOME-PC");
        var academy = TestDevice.Create("학원 USB", "ACADEMY-PC");
        await RegisterAsync(client, home);
        await RegisterAsync(client, academy);
        await PairAsync(client, home, academy);
        var (transfer, bytes) = await CreateAcceptedTransferAsync(client, home, academy);

        var upload = await SendChunkedBytesAsync(
            client,
            home,
            $"/api/transfers/{transfer.Id}/content?offset=0",
            bytes);

        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
        Assert.False(File.Exists(factory.PayloadPath(transfer.Id)));
    }

    private static async Task<(TransferDto Transfer, byte[] Bytes)> CreateAcceptedTransferAsync(
        HttpClient client,
        TestDevice sender,
        TestDevice recipient)
    {
        var bytes = "accepted payload"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var created = await SendAsync(client, sender, HttpMethod.Post, "/api/transfers", new CreateTransferRequest(
            [recipient.Id],
            new TransferManifestDto("accepted.txt", bytes.Length, hash, [new TransferFileDto("accepted.txt", bytes.Length)])));
        created.EnsureSuccessStatusCode();
        var transfer = await created.Content.ReadFromJsonAsync<TransferDto>() ?? throw new InvalidOperationException();
        var accepted = await SendAsync(client, recipient, HttpMethod.Post, $"/api/transfers/{transfer.Id}/respond", new RespondTransferRequest(true));
        accepted.EnsureSuccessStatusCode();
        return (transfer, bytes);
    }

    private static async Task RegisterAsync(HttpClient client, TestDevice device)
    {
        var response = await client.PostAsJsonAsync("/api/devices/register", new RegisterDeviceRequest(
            device.Id,
            device.Secret,
            device.Name,
            device.Host,
            device.ReceiveOnly,
            device.SessionId));
        response.EnsureSuccessStatusCode();
    }

    private static async Task PairAsync(HttpClient client, TestDevice initiator, TestDevice joiner)
    {
        var createdResponse = await SendAsync(client, initiator, HttpMethod.Post, "/api/pairings");
        var created = await createdResponse.Content.ReadFromJsonAsync<PairingDto>() ?? throw new InvalidOperationException();
        var joinedResponse = await SendAsync(client, joiner, HttpMethod.Post, "/api/pairings/join", new JoinPairingRequest(created.Code));
        var joined = await joinedResponse.Content.ReadFromJsonAsync<PairingDto>() ?? throw new InvalidOperationException();
        Assert.Equal(joiner.Name, joined.JoiningDeviceName);
        Assert.Equal(joiner.Host, joined.JoiningHostName);
        var approved = await SendAsync(client, initiator, HttpMethod.Post, $"/api/pairings/{joined.Id}/approve");
        approved.EnsureSuccessStatusCode();
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        TestDevice device,
        HttpMethod method,
        string path,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Device-Id", device.Id.ToString());
        request.Headers.Add("X-Device-Token", device.Secret);
        request.Headers.Add("X-Session-Id", device.SessionId);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendBytesAsync(
        HttpClient client,
        TestDevice device,
        string path,
        byte[] bytes)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-Device-Id", device.Id.ToString());
        request.Headers.Add("X-Device-Token", device.Secret);
        request.Headers.Add("X-Session-Id", device.SessionId);
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = new("application/octet-stream");
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> SendChunkedBytesAsync(
        HttpClient client,
        TestDevice device,
        string path,
        byte[] bytes)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-Device-Id", device.Id.ToString());
        request.Headers.Add("X-Device-Token", device.Secret);
        request.Headers.Add("X-Session-Id", device.SessionId);
        request.Headers.TransferEncodingChunked = true;
        request.Content = new StreamContent(new NonSeekableReadStream(bytes));
        request.Content.Headers.ContentType = new("application/octet-stream");
        return client.SendAsync(request);
    }

    private sealed class NonSeekableReadStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed record TestDevice(Guid Id, string Secret, string Name, string Host, bool ReceiveOnly, string SessionId)
    {
        public static TestDevice Create(string name, string host, bool receiveOnly = false) =>
            new(Guid.NewGuid(), Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), name, host, receiveOnly, Guid.NewGuid().ToString("N"));
    }

    private sealed class BridgeServerFactory : WebApplicationFactory<Program>
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "pcbridge-api-tests", Guid.NewGuid().ToString("N"));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("PcBridge:DataDirectory", _root);
        }

        public string PayloadPath(Guid transferId) =>
            Path.Combine(_root, "payloads", transferId.ToString("N") + ".payload");

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
    }
}
