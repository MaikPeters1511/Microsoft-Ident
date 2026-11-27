using System.Security.Cryptography;

namespace App.Specs.Support;

/// <summary>RFC 6238 wie eine Authenticator-App: SHA-1, 6 Stellen, 30 Sekunden.</summary>
public static class Totp
{
    /// <summary>Nummer des laufenden 30-Sekunden-Fensters.</summary>
    public static long Window() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;

    public static string Code(string base32Key, int stepOffset = 0) => CodeAt(base32Key, Window() + stepOffset);

    public static string CodeAt(string base32Key, long window)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var key = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in base32Key)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c);
            bits += 5;
            if (bits < 8) continue;
            key.Add((byte)(buffer >> (bits - 8)));
            bits -= 8;
        }

        var counter = BitConverter.GetBytes(window);
        Array.Reverse(counter);
        var hash = HMACSHA1.HashData(key.ToArray(), counter);
        var offset = hash[^1] & 0xf;
        var value = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6");
    }
}
