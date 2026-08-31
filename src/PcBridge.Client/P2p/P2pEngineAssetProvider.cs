using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace PcBridge.Client.P2p;

public sealed record P2pEngineAssets(string EngineHtmlPath, string PeerJsPath);

public static class P2pEngineAssetProvider
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);
    private const string EngineResourceName = "PcBridge.Client.P2pAssets.engine.html";
    private const string PeerJsResourceName = "PcBridge.Client.P2pAssets.peerjs.min.js";
    private const string EngineSha256 = "EA1B9038616901D6B7193B55A48276EC070FD2ADC304115A7830433CDD06C33C";
    private const string PeerJsSha256 = "7604D8C31BEC4F134B0D15C2D80B1D095EA18AF005354F439F14291FCD7B4168";

    public static async Task<P2pEngineAssets> PrepareAsync(
        string userDataDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userDataDirectory);
        var engineDirectory = Path.Combine(
            Path.GetFullPath(userDataDirectory),
            "engine",
            EngineSha256[..12]);
        Directory.CreateDirectory(engineDirectory);

        var enginePath = Path.Combine(engineDirectory, "engine.html");
        var peerJsPath = Path.Combine(engineDirectory, "peerjs.min.js");
        await MaterializeAsync(
            EngineResourceName,
            EngineSha256,
            enginePath,
            cancellationToken);
        await MaterializeAsync(
            PeerJsResourceName,
            PeerJsSha256,
            peerJsPath,
            cancellationToken);
        return new P2pEngineAssets(enginePath, peerJsPath);
    }

    private static async Task MaterializeAsync(
        string resourceName,
        string approvedSha256,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        if (File.Exists(destinationPath) &&
            string.Equals(
                await ComputeSha256Async(destinationPath, cancellationToken),
                approvedSha256,
                StringComparison.Ordinal))
        {
            return;
        }

        var assembly = typeof(P2pEngineAssetProvider).Assembly;
        await using var resource = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"내장 P2P 자산을 찾을 수 없습니다: {resourceName}");
        using var memory = new MemoryStream();
        await resource.CopyToAsync(memory, cancellationToken);
        var resourceBytes = memory.ToArray();
        byte[] bytes;
        try
        {
            // Git may check text assets out as CRLF on Windows. Canonicalize them
            // before hashing and extraction so the approved bytes are reproducible.
            var text = StrictUtf8.GetString(resourceBytes)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n');
            bytes = StrictUtf8.GetBytes(text);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(resourceBytes);
        }
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!string.Equals(actualHash, approvedSha256, StringComparison.Ordinal))
        {
            CryptographicOperations.ZeroMemory(bytes);
            throw new InvalidDataException("내장 P2P 자산의 무결성 검증에 실패했습니다.");
        }

        var temporaryPath = destinationPath + $".{Guid.NewGuid():N}.new";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken);
            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static async Task<string> ComputeSha256Async(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
    }
}

public static class P2pEngineOriginPolicy
{
    public static bool IsAllowed(Uri expectedEngineUri, string? source)
    {
        ArgumentNullException.ThrowIfNull(expectedEngineUri);
        if (!expectedEngineUri.IsFile ||
            !Uri.TryCreate(source, UriKind.Absolute, out var sourceUri) ||
            !sourceUri.IsFile ||
            !string.IsNullOrEmpty(sourceUri.Query) ||
            !string.IsNullOrEmpty(sourceUri.Fragment))
        {
            return false;
        }

        return string.Equals(
            Path.GetFullPath(expectedEngineUri.LocalPath),
            Path.GetFullPath(sourceUri.LocalPath),
            StringComparison.OrdinalIgnoreCase);
    }
}
