using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace EvoMute.Updates;

/// <summary>
/// Says who published a package. The hash in the feed comes from the same place as the package, so it only finds damage;
/// this is made with a key that never leaves its owner. It travels in the release notes of the feed, the one free text
/// every source hands on, as a comment that no Markdown viewer shows. ECDSA on P-256 with SHA-256.
/// </summary>
public static partial class ReleaseSignature
{
    private const string Start = "<!-- evomute-signature:";

    /// <summary>What is signed. The same text is built by scripts/sign-release.ps1.</summary>
    public static byte[] Message(string packageId, string version, string sha256, long size, string channel) =>
        Encoding.UTF8.GetBytes(string.Join(
            '\n', "EvoMute release", packageId, version, sha256.ToUpperInvariant(),
            size.ToString(CultureInfo.InvariantCulture), channel));

    /// <param name="publicKey">The public key as base64 of its SubjectPublicKeyInfo.</param>
    public static bool Verify(string publicKey, string? notes, byte[] message)
    {
        if (notes is null || Comment().Match(notes) is not { Success: true } comment)
        {
            return false;
        }

        try
        {
            using var key = ECDsa.Create();
            var rawKey = Convert.FromBase64String(publicKey);
            key.ImportSubjectPublicKeyInfo(rawKey, out var bytesRead);
            if (bytesRead != rawKey.Length || key.KeySize != 256)
            {
                return false;
            }

            return key.VerifyData(message, Convert.FromBase64String(comment.Groups[1].Value), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>The notes with the signature added.</summary>
    public static string Sign(ECDsa key, string? notes, byte[] message) =>
        $"{Strip(notes)}\n{Start}{Convert.ToBase64String(key.SignData(message, HashAlgorithmName.SHA256))} -->";

    /// <summary>The notes as written, without the signature.</summary>
    public static string Strip(string? notes) => notes is null ? "" : Comment().Replace(notes, "").TrimEnd();

    [GeneratedRegex("<!-- evomute-signature:([A-Za-z0-9+/=]+) -->")]
    private static partial Regex Comment();
}
