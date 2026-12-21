using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Landas.Tests.Support;

/// <summary>Encrypts the way the walker's browser does, so tests can check what the server ends up with.</summary>
public sealed record SealedBox(string Iv, string Ct)
{
    public static string RandomText(int bytes) => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(bytes));

    public static SealedBox Seal(string key, string id, string label, string plain)
    {
        var iv = RandomNumberGenerator.GetBytes(12);
        var text = Encoding.UTF8.GetBytes(plain);
        var sealedText = new byte[text.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(WebEncoders.Base64UrlDecode(key), 16);
        aes.Encrypt(iv, text, sealedText, tag, BoundTo(id, label));
        return new SealedBox(WebEncoders.Base64UrlEncode(iv), WebEncoders.Base64UrlEncode([.. sealedText, .. tag]));
    }

    /// <summary>Throws when the key, share or label is not the one it was sealed for.</summary>
    public string Open(string key, string id, string label)
    {
        var bytes = WebEncoders.Base64UrlDecode(Ct);
        var plain = new byte[bytes.Length - 16];
        using var aes = new AesGcm(WebEncoders.Base64UrlDecode(key), 16);
        aes.Decrypt(WebEncoders.Base64UrlDecode(Iv), bytes.AsSpan(..^16), bytes.AsSpan(^16..), plain, BoundTo(id, label));
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] BoundTo(string id, string label) => Encoding.UTF8.GetBytes($"landas-hatid:v1:{id}:{label}");
}
