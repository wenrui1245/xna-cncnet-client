#nullable enable
namespace ClientUpdater;

using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Rampastring.Tools;

/// <summary>Authenticates update metadata independently of the download server.</summary>
public static class SignedUpdates
{
    // The matching private key stays on the publisher's Windows account, protected by DPAPI.
    private const string PublicKey = "<RSAKeyValue><Modulus>n2DYDKkmPiivH9rUveQhiKTeimCiEqsgrgHovoR1FaCNqFQCzpdGl9KQUJWtlPtVIaRF5u1LO3XV6GuLIq7lgMa9el+a0nurMPg3XIvC9EdxMfYb/8943/dYz+2/ku/31kHYGKfTBLPKcgB6Sfz4WN5/XNf4Bxw7gQCjQjJDTkhFNZX2w2cFP+t3x5ducmLvHz4jghxNlcTsKV9zN1gvQZxltuZqdIj78KuyRhK69bG6kqgH8YvedM4h++A86VS1Dxy8hyrkxdzOoQhQVIzvRzK+lnzCIUT7XT9MEvYkEQ8daD4BS+EpSgRJjEg9WteiJbB96MpmKDxOTuLJE5CnqcAJfLYy9xYunTxvOdiCO3BxsbgYsKgi1UgRVCMf8uG6/CFVgq9PHZvyln67ho3LGvh8euT0RX4NjRRJgbY2P04KcjPUkkflt5UX/flQZQGQLBtu2Ws5N3MDGUuwzYb51FJkuLxHWzex2AprmHXAoHeLHLj+Thce4aYyqBshroWR</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

    public static void RequireHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidDataException("Updates require an HTTPS URL.");
    }

    public static bool VerifySignature(byte[] content, byte[] signature)
    {
        using var rsa = RSA.Create();
        rsa.FromXmlString(PublicKey);
        return rsa.VerifyData(content, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    internal static async Task VerifyDownloadedFileAsync(HttpClient client, string localFile, string remoteUrl)
    {
        RequireHttps(remoteUrl);
        if (new FileInfo(localFile).Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Update metadata is too large.");

        string encoded = await client.GetStringAsync(remoteUrl + ".sig").ConfigureAwait(false);
        if (encoded.Length > 2048 || !VerifySignature(File.ReadAllBytes(localFile), Convert.FromBase64String(encoded)))
            throw new CryptographicException("The update signature is missing or invalid.");
    }

    internal static void ValidateManifest(IniFile version, string installedVersionPath)
    {
        if (!long.TryParse(version.GetStringValue("Security", "ValidUntil", ""), out long expires) ||
            expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            throw new InvalidDataException("The signed update manifest has expired.");

        if (!long.TryParse(version.GetStringValue("Security", "Sequence", ""), out long sequence))
            throw new InvalidDataException("The update manifest has no release sequence.");

        if (File.Exists(installedVersionPath))
        {
            var installed = new IniFile(installedVersionPath);
            if (!long.TryParse(installed.GetStringValue("Security", "Sequence", "0"), out long previous))
                previous = 0;
            if (sequence < previous)
                throw new InvalidDataException("An older update manifest was rejected.");
        }
    }

    internal static void ValidateRelativePath(string filename, string? gamePath = null)
    {
        string root = Path.GetFullPath(gamePath ?? Updater.GamePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(Path.Combine(root, filename));
        if (Path.IsPathRooted(filename) || !target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || filename.IndexOf(':') >= 0)
            throw new InvalidDataException("An update path escapes the game directory.");
    }

    internal static bool IsNewRelease(IniFile version, string installedVersionPath)
    {
        if (!File.Exists(installedVersionPath))
            return true;

        var installed = new IniFile(installedVersionPath);
        if (!long.TryParse(installed.GetStringValue("Security", "Sequence", "0"), out long previous))
            previous = 0;
        if (!long.TryParse(version.GetStringValue("Security", "Sequence", "0"), out long current))
            return false;

        return current > previous;
    }
}
