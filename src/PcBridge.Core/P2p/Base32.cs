namespace PcBridge.Core.P2p;

internal static class Base32
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return string.Empty;

        var output = new char[(data.Length * 8 + 4) / 5];
        var buffer = 0;
        var bitsInBuffer = 0;
        var outputIndex = 0;

        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bitsInBuffer += 8;
            while (bitsInBuffer >= 5)
            {
                bitsInBuffer -= 5;
                output[outputIndex++] = Alphabet[(buffer >> bitsInBuffer) & 31];
            }
        }

        if (bitsInBuffer > 0)
        {
            output[outputIndex++] = Alphabet[(buffer << (5 - bitsInBuffer)) & 31];
        }

        return new string(output, 0, outputIndex);
    }
}
