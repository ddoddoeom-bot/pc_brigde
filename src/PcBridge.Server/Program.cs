using PcBridge.Core.Contracts;
using PcBridge.Core.Domain;
using PcBridge.Server;
using PcBridge.Server.Storage;

var builder = WebApplication.CreateBuilder(args);
var dataDirectory = builder.Configuration["PcBridge:DataDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDirectory);
var repository = new JsonBridgeRepository(Path.Combine(dataDirectory, "state.json"));
var state = await repository.LoadAsync();
builder.Services.AddSingleton(new BridgeHost(repository, new PayloadStore(Path.Combine(dataDirectory, "payloads")), state));

var app = builder.Build();
if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.MapGet("/", () => Results.Ok(new { name = "PC Bridge Relay", status = "ok" }));

app.MapPost("/api/devices/register", async (RegisterDeviceRequest request, BridgeHost host, CancellationToken ct) =>
{
    var result = host.Register(request.DeviceId, request.DeviceSecret, request.DisplayName, request.HostName, request.ReceiveOnly, request.SessionId, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToDeviceDto(result.Value!, DateTimeOffset.UtcNow));
});

app.MapPost("/api/devices/heartbeat", async (HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToDeviceDto(auth.Value!, DateTimeOffset.UtcNow));
});

app.MapGet("/api/devices/trusted", (HttpRequest request, BridgeHost host) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var devices = auth.Value!.TrustedDeviceIds.Where(host.State.Devices.ContainsKey)
        .Select(id => ToDeviceDto(host.State.Devices[id], DateTimeOffset.UtcNow))
        .OrderByDescending(device => device.IsOnline).ThenBy(device => device.DisplayName).ToArray();
    return Results.Ok(devices);
});

app.MapPut("/api/devices/me/settings", async (UpdateDeviceSettingsRequest settings, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    auth.Value!.ReceiveOnly = settings.ReceiveOnly;
    auth.Value.SoundsEnabled = settings.SoundsEnabled;
    await host.SaveAsync(ct);
    return Results.Ok(ToDeviceDto(auth.Value, DateTimeOffset.UtcNow));
});

app.MapPost("/api/pairings", async (HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.CreatePairing(auth.Value!.Id, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToPairingDto(result.Value!, host.State));
});

app.MapPost("/api/pairings/join", async (JoinPairingRequest join, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.JoinPairing(auth.Value!.Id, join.Code, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToPairingDto(result.Value!, host.State));
});

app.MapGet("/api/pairings/pending", (HttpRequest request, BridgeHost host) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    return Results.Ok(host.State.Pairings.Values
        .Where(pairing => pairing.InitiatorDeviceId == auth.Value!.Id || pairing.JoiningDeviceId == auth.Value.Id)
        .Where(pairing => pairing.Status is PairingStatus.Created or PairingStatus.AwaitingApproval)
        .Select(pairing => ToPairingDto(pairing, host.State)).ToArray());
});

app.MapPost("/api/pairings/{pairingId:guid}/approve", async (Guid pairingId, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.ApprovePairing(auth.Value!.Id, pairingId, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToPairingDto(result.Value!, host.State));
});

app.MapPost("/api/transfers", async (CreateTransferRequest create, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var manifest = new TransferManifest(create.Manifest.PayloadName, create.Manifest.TotalBytes, create.Manifest.Sha256,
        create.Manifest.Files.Select(file => new TransferFile(file.RelativePath, file.Size)).ToArray());
    var result = host.Service.CreateTransfer(auth.Value!.Id, create.RecipientDeviceIds, manifest, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToTransferDto(result.Value!, host.State));
});

app.MapGet("/api/transfers/incoming", (HttpRequest request, BridgeHost host) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var transfers = host.State.Transfers.Values
        .Where(transfer => transfer.Deliveries.TryGetValue(auth.Value!.Id, out var delivery) && delivery.Status is not DeliveryStatus.Completed and not DeliveryStatus.Rejected and not DeliveryStatus.Cancelled)
        .OrderByDescending(transfer => transfer.CreatedAtUtc).Select(transfer => ToTransferDto(transfer, host.State)).ToArray();
    return Results.Ok(transfers);
});

app.MapGet("/api/transfers/outgoing", (HttpRequest request, BridgeHost host) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    return Results.Ok(host.State.Transfers.Values.Where(transfer => transfer.SenderDeviceId == auth.Value!.Id)
        .OrderByDescending(transfer => transfer.CreatedAtUtc).Select(transfer => ToTransferDto(transfer, host.State)).ToArray());
});

app.MapPost("/api/transfers/{transferId:guid}/respond", async (Guid transferId, RespondTransferRequest response, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.RespondToTransfer(auth.Value!.Id, transferId, response.Accept, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    return Results.Ok(ToTransferDto(result.Value!, host.State));
});

app.MapPost("/api/transfers/{transferId:guid}/cancel", async (Guid transferId, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.CancelTransfer(auth.Value!.Id, transferId, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    if (result.Value!.Deliveries.Values.All(delivery => delivery.Status is DeliveryStatus.Completed or DeliveryStatus.Rejected or DeliveryStatus.Cancelled or DeliveryStatus.Failed))
        await host.Payloads.DeleteAsync(transferId);
    return Results.Ok(ToTransferDto(result.Value, host.State));
});

app.MapGet("/api/transfers/{transferId:guid}/upload-offset", async (Guid transferId, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    if (!host.State.Transfers.TryGetValue(transferId, out var transfer) || transfer.SenderDeviceId != auth.Value!.Id)
        return ToError(BridgeError.NotFound, "전송을 찾을 수 없습니다.");
    return Results.Ok(new OffsetDto(await host.Payloads.GetOffsetAsync(transferId, ct)));
});

app.MapPut("/api/transfers/{transferId:guid}/content", async (Guid transferId, long offset, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    if (!host.State.Transfers.TryGetValue(transferId, out var transfer) || transfer.SenderDeviceId != auth.Value!.Id)
        return ToError(BridgeError.NotFound, "전송을 찾을 수 없습니다.");
    if (!transfer.Deliveries.Values.Any(delivery => delivery.Status == DeliveryStatus.Accepted))
        return ToError(BridgeError.AcceptanceRequired, "상대 장치의 수락이 필요합니다.");
    if (offset < 0 || request.ContentLength is not long length || length < 0 || offset > transfer.Manifest.TotalBytes
        || length > transfer.Manifest.TotalBytes - offset || length == 0 && offset != transfer.Manifest.TotalBytes)
        return ToError(BridgeError.InvalidRequest, "전송 크기 또는 이어받기 위치가 요청 정보와 일치하지 않습니다.");

    try
    {
        var newOffset = await host.Payloads.AppendAsync(transferId, request.Body, offset, ct);
        if (newOffset == transfer.Manifest.TotalBytes && !transfer.PayloadUploaded)
        {
            var uploaded = host.Service.MarkUploaded(auth.Value.Id, transferId, DateTimeOffset.UtcNow);
            if (!uploaded.IsSuccess) return ToError(uploaded.Error, uploaded.Message!);
            await host.SaveAsync(ct);
        }
        return Results.Ok(new OffsetDto(newOffset));
    }
    catch (PayloadOffsetException exception)
    {
        return Results.Conflict(new ApiError("OffsetMismatch", exception.Message));
    }
}).WithMetadata(new Microsoft.AspNetCore.Mvc.DisableRequestSizeLimitAttribute());

app.MapGet("/api/transfers/{transferId:guid}/content", async (Guid transferId, long offset, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    if (!host.State.Transfers.TryGetValue(transferId, out var transfer) || !transfer.Deliveries.TryGetValue(auth.Value!.Id, out var delivery)
        || delivery.Status is not DeliveryStatus.Ready and not DeliveryStatus.Completed)
        return ToError(BridgeError.NotFound, "다운로드할 파일을 찾을 수 없습니다.");
    try
    {
        var stream = await host.Payloads.OpenReadAsync(transferId, offset, ct);
        return Results.Stream(stream, "application/octet-stream", transfer.Manifest.PayloadName, enableRangeProcessing: false);
    }
    catch (PayloadOffsetException exception)
    {
        return Results.Conflict(new ApiError("OffsetMismatch", exception.Message));
    }
});

app.MapPost("/api/transfers/{transferId:guid}/complete", async (Guid transferId, CompleteTransferRequest complete, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var result = host.Service.CompleteDelivery(auth.Value!.Id, transferId, complete.Sha256, DateTimeOffset.UtcNow);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    await host.SaveAsync(ct);
    if (result.Value!.Deliveries.Values.All(delivery => delivery.Status is DeliveryStatus.Completed or DeliveryStatus.Rejected or DeliveryStatus.Cancelled or DeliveryStatus.Failed))
        await host.Payloads.DeleteAsync(transferId);
    return Results.Ok(ToTransferDto(result.Value, host.State));
});

app.MapGet("/api/history", (Guid? peerId, HttpRequest request, BridgeHost host) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    return Results.Ok(host.Service.GetHistory(auth.Value!.Id, peerId).Select(transfer => ToTransferDto(transfer, host.State)).ToArray());
});

app.MapPost("/api/history/delete", async (DeleteHistoryRequest delete, HttpRequest request, BridgeHost host, CancellationToken ct) =>
{
    var auth = host.Authenticate(request, DateTimeOffset.UtcNow);
    if (!auth.IsSuccess) return ToError(auth.Error, auth.Message!);
    var ids = delete.TransferIds?.ToArray();
    var requested = ids?.ToHashSet();
    var removableIds = host.Service.GetHistory(auth.Value!.Id)
        .Where(transfer => requested is null || requested.Contains(transfer.Id))
        .Select(transfer => transfer.Id)
        .ToArray();
    var result = host.Service.DeleteHistory(auth.Value!.Id, ids);
    if (!result.IsSuccess) return ToError(result.Error, result.Message!);
    foreach (var id in removableIds) await host.Payloads.DeleteAsync(id);
    await host.SaveAsync(ct);
    return Results.Ok(new DeletedDto(result.Value));
});

app.Run();

static DeviceDto ToDeviceDto(DeviceRecord device, DateTimeOffset now) =>
    new(device.Id, device.DisplayName, device.CurrentHostName, device.ReceiveOnly, now - device.LastSeenUtc < TimeSpan.FromSeconds(15));

static PairingDto ToPairingDto(PairingRecord pairing, BridgeState state)
{
    state.Devices.TryGetValue(pairing.InitiatorDeviceId, out var initiator);
    DeviceRecord? joiner = null;
    if (pairing.JoiningDeviceId is Guid joinerId) state.Devices.TryGetValue(joinerId, out joiner);
    return new PairingDto(
        pairing.Id,
        pairing.Code,
        pairing.VerificationNumber,
        pairing.InitiatorDeviceId,
        initiator?.DisplayName ?? "알 수 없는 장치",
        initiator?.CurrentHostName ?? string.Empty,
        pairing.JoiningDeviceId,
        joiner?.DisplayName,
        joiner?.CurrentHostName,
        pairing.Status.ToString(),
        pairing.ExpiresAtUtc);
}

static TransferDto ToTransferDto(TransferRecord transfer, BridgeState state) => new(
    transfer.Id, transfer.SenderDeviceId,
    state.Devices.TryGetValue(transfer.SenderDeviceId, out var sender) ? sender.DisplayName : "알 수 없는 장치",
    transfer.SenderHostName,
    new TransferManifestDto(transfer.Manifest.PayloadName, transfer.Manifest.TotalBytes, transfer.Manifest.Sha256,
        transfer.Manifest.Files.Select(file => new TransferFileDto(file.RelativePath, file.Size)).ToArray()),
    transfer.CreatedAtUtc, transfer.UploadedAtUtc, transfer.PayloadUploaded,
    transfer.Deliveries.Values.Select(delivery => new DeliveryDto(delivery.RecipientDeviceId,
        state.Devices.TryGetValue(delivery.RecipientDeviceId, out var recipient) ? recipient.DisplayName : "알 수 없는 장치",
        delivery.Status.ToString(), delivery.RespondedAtUtc, delivery.CompletedAtUtc, delivery.FailureReason)).ToArray());

static IResult ToError(BridgeError error, string message)
{
    var status = error switch
    {
        BridgeError.Unauthorized => StatusCodes.Status401Unauthorized,
        BridgeError.ReceiveOnly or BridgeError.NotTrusted => StatusCodes.Status403Forbidden,
        BridgeError.NotFound => StatusCodes.Status404NotFound,
        BridgeError.Conflict or BridgeError.InvalidState or BridgeError.AcceptanceRequired => StatusCodes.Status409Conflict,
        BridgeError.PairingExpired => StatusCodes.Status410Gone,
        BridgeError.HashMismatch => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status400BadRequest
    };
    return Results.Json(new ApiError(error.ToString(), message), statusCode: status);
}

public partial class Program;
