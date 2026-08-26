namespace PcBridge.Core.Domain;

public sealed class BridgeService
{
    private readonly BridgeState _state;
    private readonly ICodeGenerator _codes;
    private readonly object _gate = new();

    public BridgeService(BridgeState state, ICodeGenerator codes)
    {
        _state = state;
        _codes = codes;
    }

    public Result<DeviceRecord> RegisterDevice(
        Guid id,
        string secretHash,
        string displayName,
        string currentHostName,
        bool receiveOnly,
        DateTimeOffset now)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(secretHash) || string.IsNullOrWhiteSpace(displayName))
        {
            return Result<DeviceRecord>.Fail(BridgeError.InvalidRequest, "장치 정보가 올바르지 않습니다.");
        }

        lock (_gate)
        {
            if (!_state.Devices.TryGetValue(id, out var device))
            {
                device = new DeviceRecord { Id = id, SecretHash = secretHash };
                _state.Devices.Add(id, device);
            }

            device.DisplayName = displayName.Trim();
            device.CurrentHostName = currentHostName.Trim();
            device.ReceiveOnly = receiveOnly;
            device.LastSeenUtc = now;
            return Result<DeviceRecord>.Ok(device);
        }
    }

    public Result<DeviceRecord> GetDevice(Guid id)
    {
        lock (_gate)
        {
            return _state.Devices.TryGetValue(id, out var device)
                ? Result<DeviceRecord>.Ok(device)
                : Result<DeviceRecord>.Fail(BridgeError.NotFound, "장치를 찾을 수 없습니다.");
        }
    }

    public Result<PairingRecord> CreatePairing(Guid initiatorDeviceId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Devices.ContainsKey(initiatorDeviceId))
            {
                return Result<PairingRecord>.Fail(BridgeError.NotFound, "장치를 찾을 수 없습니다.");
            }

            var pairing = new PairingRecord
            {
                Id = Guid.NewGuid(),
                Code = _codes.PairingCode(),
                VerificationNumber = _codes.VerificationNumber(),
                InitiatorDeviceId = initiatorDeviceId,
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(10),
                Status = PairingStatus.Created
            };
            _state.Pairings.Add(pairing.Id, pairing);
            return Result<PairingRecord>.Ok(pairing);
        }
    }

    public Result<PairingRecord> JoinPairing(Guid joiningDeviceId, string code, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Devices.ContainsKey(joiningDeviceId))
            {
                return Result<PairingRecord>.Fail(BridgeError.NotFound, "장치를 찾을 수 없습니다.");
            }

            var pairing = _state.Pairings.Values.FirstOrDefault(item =>
                item.Code == code && item.Status == PairingStatus.Created);
            if (pairing is null)
            {
                return Result<PairingRecord>.Fail(BridgeError.NotFound, "유효한 연결 코드를 찾을 수 없습니다.");
            }

            if (now > pairing.ExpiresAtUtc)
            {
                pairing.Status = PairingStatus.Expired;
                return Result<PairingRecord>.Fail(BridgeError.PairingExpired, "연결 코드가 만료되었습니다.");
            }

            if (pairing.InitiatorDeviceId == joiningDeviceId)
            {
                return Result<PairingRecord>.Fail(BridgeError.InvalidRequest, "같은 장치를 연결할 수 없습니다.");
            }

            pairing.JoiningDeviceId = joiningDeviceId;
            pairing.Status = PairingStatus.AwaitingApproval;
            return Result<PairingRecord>.Ok(pairing);
        }
    }

    public Result<PairingRecord> ApprovePairing(Guid initiatorDeviceId, Guid pairingId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Pairings.TryGetValue(pairingId, out var pairing))
            {
                return Result<PairingRecord>.Fail(BridgeError.NotFound, "연결 요청을 찾을 수 없습니다.");
            }

            if (pairing.InitiatorDeviceId != initiatorDeviceId)
            {
                return Result<PairingRecord>.Fail(BridgeError.Unauthorized, "승인 권한이 없습니다.");
            }

            if (now > pairing.ExpiresAtUtc)
            {
                pairing.Status = PairingStatus.Expired;
                return Result<PairingRecord>.Fail(BridgeError.PairingExpired, "연결 요청이 만료되었습니다.");
            }

            if (pairing.Status != PairingStatus.AwaitingApproval || pairing.JoiningDeviceId is null)
            {
                return Result<PairingRecord>.Fail(BridgeError.InvalidState, "승인할 수 없는 연결 상태입니다.");
            }

            var joiningDeviceId = pairing.JoiningDeviceId.Value;
            _state.Devices[initiatorDeviceId].TrustedDeviceIds.Add(joiningDeviceId);
            _state.Devices[joiningDeviceId].TrustedDeviceIds.Add(initiatorDeviceId);
            pairing.Status = PairingStatus.Approved;
            return Result<PairingRecord>.Ok(pairing);
        }
    }

    public Result<TransferRecord> CreateTransfer(
        Guid senderDeviceId,
        IReadOnlyCollection<Guid> recipientDeviceIds,
        TransferManifest manifest,
        DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Devices.TryGetValue(senderDeviceId, out var sender))
            {
                return Result<TransferRecord>.Fail(BridgeError.NotFound, "보내는 장치를 찾을 수 없습니다.");
            }

            if (sender.ReceiveOnly)
            {
                return Result<TransferRecord>.Fail(BridgeError.ReceiveOnly, "이 장치는 수신 전용입니다.");
            }

            var recipients = recipientDeviceIds.Where(id => id != senderDeviceId).Distinct().ToArray();
            if (recipients.Length == 0 || manifest.TotalBytes <= 0 || string.IsNullOrWhiteSpace(manifest.Sha256))
            {
                return Result<TransferRecord>.Fail(BridgeError.InvalidRequest, "전송 대상이나 파일 정보가 올바르지 않습니다.");
            }

            foreach (var recipient in recipients)
            {
                if (!_state.Devices.ContainsKey(recipient))
                {
                    return Result<TransferRecord>.Fail(BridgeError.NotFound, "받는 장치를 찾을 수 없습니다.");
                }

                if (!sender.TrustedDeviceIds.Contains(recipient))
                {
                    return Result<TransferRecord>.Fail(BridgeError.NotTrusted, "신뢰된 장치만 선택할 수 있습니다.");
                }
            }

            var transfer = new TransferRecord
            {
                Id = Guid.NewGuid(),
                SenderDeviceId = senderDeviceId,
                SenderHostName = sender.CurrentHostName,
                Manifest = manifest,
                CreatedAtUtc = now,
                Deliveries = recipients.ToDictionary(
                    recipient => recipient,
                    recipient => new DeliveryRecord { RecipientDeviceId = recipient })
            };
            _state.Transfers.Add(transfer.Id, transfer);
            return Result<TransferRecord>.Ok(transfer);
        }
    }

    public Result<TransferRecord> RespondToTransfer(
        Guid recipientDeviceId,
        Guid transferId,
        bool accept,
        DateTimeOffset now)
    {
        lock (_gate)
        {
            var found = FindDelivery(recipientDeviceId, transferId);
            if (!found.IsSuccess)
            {
                return Result<TransferRecord>.Fail(found.Error, found.Message!);
            }

            var (transfer, delivery) = found.Value;
            if (delivery.Status != DeliveryStatus.Pending)
            {
                return Result<TransferRecord>.Fail(BridgeError.InvalidState, "이미 응답한 전송 요청입니다.");
            }

            delivery.Status = accept
                ? transfer.PayloadUploaded ? DeliveryStatus.Ready : DeliveryStatus.Accepted
                : DeliveryStatus.Rejected;
            delivery.RespondedAtUtc = now;
            return Result<TransferRecord>.Ok(transfer);
        }
    }

    public Result<TransferRecord> CancelTransfer(
        Guid actorDeviceId,
        Guid transferId,
        DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Transfers.TryGetValue(transferId, out var transfer))
            {
                return Result<TransferRecord>.Fail(BridgeError.NotFound, "전송을 찾을 수 없습니다.");
            }

            if (transfer.SenderDeviceId == actorDeviceId)
            {
                foreach (var delivery in transfer.Deliveries.Values.Where(delivery => !IsTerminal(delivery.Status)))
                {
                    delivery.Status = DeliveryStatus.Cancelled;
                    delivery.RespondedAtUtc ??= now;
                }

                return Result<TransferRecord>.Ok(transfer);
            }

            if (!transfer.Deliveries.TryGetValue(actorDeviceId, out var recipientDelivery))
            {
                return Result<TransferRecord>.Fail(BridgeError.Unauthorized, "이 전송을 취소할 권한이 없습니다.");
            }

            if (IsTerminal(recipientDelivery.Status))
            {
                return Result<TransferRecord>.Fail(BridgeError.InvalidState, "이미 종료된 전송입니다.");
            }

            recipientDelivery.Status = DeliveryStatus.Cancelled;
            recipientDelivery.RespondedAtUtc = now;
            return Result<TransferRecord>.Ok(transfer);
        }
    }

    public Result<TransferRecord> MarkUploaded(Guid senderDeviceId, Guid transferId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_state.Transfers.TryGetValue(transferId, out var transfer))
            {
                return Result<TransferRecord>.Fail(BridgeError.NotFound, "전송을 찾을 수 없습니다.");
            }

            if (transfer.SenderDeviceId != senderDeviceId)
            {
                return Result<TransferRecord>.Fail(BridgeError.Unauthorized, "업로드 권한이 없습니다.");
            }

            var accepted = transfer.Deliveries.Values.Where(delivery => delivery.Status == DeliveryStatus.Accepted).ToArray();
            if (accepted.Length == 0)
            {
                return Result<TransferRecord>.Fail(BridgeError.AcceptanceRequired, "상대 장치의 수락이 필요합니다.");
            }

            transfer.PayloadUploaded = true;
            transfer.UploadedAtUtc = now;
            foreach (var delivery in accepted)
            {
                delivery.Status = DeliveryStatus.Ready;
            }

            return Result<TransferRecord>.Ok(transfer);
        }
    }

    public Result<TransferRecord> CompleteDelivery(
        Guid recipientDeviceId,
        Guid transferId,
        string sha256,
        DateTimeOffset now)
    {
        lock (_gate)
        {
            var found = FindDelivery(recipientDeviceId, transferId);
            if (!found.IsSuccess)
            {
                return Result<TransferRecord>.Fail(found.Error, found.Message!);
            }

            var (transfer, delivery) = found.Value;
            if (delivery.Status != DeliveryStatus.Ready)
            {
                return Result<TransferRecord>.Fail(BridgeError.InvalidState, "다운로드할 준비가 되지 않았습니다.");
            }

            if (!string.Equals(transfer.Manifest.Sha256, sha256, StringComparison.OrdinalIgnoreCase))
            {
                return Result<TransferRecord>.Fail(BridgeError.HashMismatch, "파일 손상 확인값이 일치하지 않습니다.");
            }

            delivery.Status = DeliveryStatus.Completed;
            delivery.CompletedAtUtc = now;
            return Result<TransferRecord>.Ok(transfer);
        }
    }

    public IReadOnlyList<TransferRecord> GetHistory(Guid viewerDeviceId, Guid? peerDeviceId = null)
    {
        lock (_gate)
        {
            return _state.Transfers.Values
                .Where(transfer => Participates(transfer, viewerDeviceId))
                .Where(transfer => peerDeviceId is null || Participates(transfer, peerDeviceId.Value))
                .OrderByDescending(transfer => transfer.CreatedAtUtc)
                .ToArray();
        }
    }

    public Result<int> DeleteHistory(Guid viewerDeviceId, IReadOnlyCollection<Guid>? transferIds = null)
    {
        lock (_gate)
        {
            if (!_state.Devices.ContainsKey(viewerDeviceId))
            {
                return Result<int>.Fail(BridgeError.NotFound, "장치를 찾을 수 없습니다.");
            }

            var requested = transferIds is null ? null : transferIds.ToHashSet();
            var removable = _state.Transfers.Values
                .Where(transfer => Participates(transfer, viewerDeviceId))
                .Where(transfer => requested is null || requested.Contains(transfer.Id))
                .Select(transfer => transfer.Id)
                .ToArray();
            foreach (var id in removable)
            {
                _state.Transfers.Remove(id);
            }

            return Result<int>.Ok(removable.Length);
        }
    }

    public BridgeState Snapshot()
    {
        lock (_gate)
        {
            return _state;
        }
    }

    private Result<(TransferRecord Transfer, DeliveryRecord Delivery)> FindDelivery(Guid recipientDeviceId, Guid transferId)
    {
        if (!_state.Transfers.TryGetValue(transferId, out var transfer))
        {
            return Result<(TransferRecord, DeliveryRecord)>.Fail(BridgeError.NotFound, "전송을 찾을 수 없습니다.");
        }

        if (!transfer.Deliveries.TryGetValue(recipientDeviceId, out var delivery))
        {
            return Result<(TransferRecord, DeliveryRecord)>.Fail(BridgeError.Unauthorized, "이 전송의 수신 장치가 아닙니다.");
        }

        return Result<(TransferRecord, DeliveryRecord)>.Ok((transfer, delivery));
    }

    private static bool Participates(TransferRecord transfer, Guid deviceId) =>
        transfer.SenderDeviceId == deviceId || transfer.Deliveries.ContainsKey(deviceId);

    private static bool IsTerminal(DeliveryStatus status) =>
        status is DeliveryStatus.Completed or DeliveryStatus.Rejected or DeliveryStatus.Failed or DeliveryStatus.Cancelled;
}
