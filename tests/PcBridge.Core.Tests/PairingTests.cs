using PcBridge.Core.Domain;

namespace PcBridge.Core.Tests;

public sealed class PairingTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ApprovePairing_establishes_mutual_trust_and_keeps_verification_number_stable()
    {
        var (service, home, academy) = CreateService();
        var created = service.CreatePairing(home, Now).Value!;
        var joined = service.JoinPairing(academy, created.Code, Now.AddMinutes(1)).Value!;

        var approved = service.ApprovePairing(home, joined.Id, Now.AddMinutes(2));

        Assert.True(approved.IsSuccess);
        Assert.Equal(created.VerificationNumber, joined.VerificationNumber);
        Assert.Contains(academy, service.GetDevice(home).Value!.TrustedDeviceIds);
        Assert.Contains(home, service.GetDevice(academy).Value!.TrustedDeviceIds);
    }

    [Fact]
    public void JoinPairing_rejects_an_expired_code()
    {
        var (service, home, academy) = CreateService();
        var pairing = service.CreatePairing(home, Now).Value!;

        var result = service.JoinPairing(academy, pairing.Code, Now.AddMinutes(11));

        Assert.False(result.IsSuccess);
        Assert.Equal(BridgeError.PairingExpired, result.Error);
    }

    private static (BridgeService Service, Guid Home, Guid Academy) CreateService()
    {
        var service = new BridgeService(new BridgeState(), new PredictableCodeGenerator());
        var home = Guid.NewGuid();
        var academy = Guid.NewGuid();
        service.RegisterDevice(home, "home-secret", "집 USB", "HOME-PC", false, Now);
        service.RegisterDevice(academy, "academy-secret", "학원 USB", "ACADEMY-PC", false, Now);
        return (service, home, academy);
    }

    private sealed class PredictableCodeGenerator : ICodeGenerator
    {
        public string PairingCode() => "58319042";
        public string VerificationNumber() => "4821";
    }
}
