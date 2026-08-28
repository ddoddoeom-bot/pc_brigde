using Microsoft.Web.WebView2.Core;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PcBridge.Client.P2p;

internal static class SharedBufferMemory
{
    private const uint FileMapWrite = 0x0002;
    private const uint FileMapRead = 0x0004;

    public static void CopyFrom(CoreWebView2SharedBuffer buffer, ReadOnlyMemory<byte> source)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if ((ulong)source.Length > buffer.Size)
        {
            throw new ArgumentOutOfRangeException(nameof(source));
        }

        var pointer = Map(buffer, FileMapWrite, source.Length);
        try
        {
            if (!MemoryMarshal.TryGetArray(source, out var segment))
            {
                segment = new ArraySegment<byte>(source.ToArray());
            }
            Marshal.Copy(segment.Array!, segment.Offset, pointer, segment.Count);
        }
        finally
        {
            UnmapViewOfFile(pointer);
        }
    }

    public static byte[] CopyTo(CoreWebView2SharedBuffer buffer, int length)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (length < 0 || (ulong)length > buffer.Size)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        var destination = new byte[length];
        var pointer = Map(buffer, FileMapRead, length);
        try
        {
            Marshal.Copy(pointer, destination, 0, length);
            return destination;
        }
        finally
        {
            UnmapViewOfFile(pointer);
        }
    }

    private static nint Map(CoreWebView2SharedBuffer buffer, uint access, int length)
    {
        var pointer = MapViewOfFile(
            buffer.FileMappingHandle.DangerousGetHandle(),
            access,
            0,
            0,
            (nuint)length);
        return pointer != nint.Zero
            ? pointer
            : throw new Win32Exception(Marshal.GetLastWin32Error(), "WebView2 공유 버퍼를 열지 못했습니다.");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint MapViewOfFile(
        nint fileMappingObject,
        uint desiredAccess,
        uint fileOffsetHigh,
        uint fileOffsetLow,
        nuint numberOfBytesToMap);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnmapViewOfFile(nint baseAddress);
}
