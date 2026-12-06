#nullable enable
using System;
using System.IO;
using System.Text;
using ClientUpdater;
using Rampastring.Tools;
using Xunit;

namespace Client.Tests;

public sealed class SignedUpdatesTests
{
    private const string FixtureSignature = "Pw9zGwfYakf8ous0ujaLTkIeMHYHfOZU2oK5mp3Mx11mEIKKe6waP/4vvsBP4Juccg8XrwuzRnTJtqjzjNa1C6QNvX35oGiyhaYlfqTy1V4LCSDgfzdAcZY42piheABITBj1ZUpCY7Z/ScmuJ1lSBDpeU54dSiYmYyHmiUWz0+sYYQBaW1fPmrowNUbeKQNkyo26GUb3mKFfkc/4BUPUdupb1xqDcYmbIOKUKPttN822FOfOdHIMhAK4MQJHbI5mChWtQpAIIbTlRHt4Z7KzA6s3usUQOFc+gdKRe8DKGA1B6KfGonH0KNwIsePKKR812VMnefdY+K8MGFeNLgmGy1pwYa2Dh6sA8aKnA2qtJulkoqOx2U4RDsqZeGD5uNgBSAOUyexFk7u00YpSIjPwYC3cIuu8HxCgWCaAT+EZD6nZ/Iht2LsoJdDY9W6ZyAu0/EbPZ1Srb8EnnbNwjEOynd6Vp1LknSd+a9R0507/SY7xZwt+83fTKFWRCmkW/Vx9";

    [Fact]
    public void AuthenticPublisherSignatureIsAccepted()
        => Assert.True(SignedUpdates.VerifySignature(Encoding.UTF8.GetBytes("War of Dawn signature regression\n"), Convert.FromBase64String(FixtureSignature)));

    [Fact]
    public void ChangedMetadataIsRejected()
        => Assert.False(SignedUpdates.VerifySignature(Encoding.UTF8.GetBytes("War of Dawn signature REGRESSION\n"), Convert.FromBase64String(FixtureSignature)));

    [Fact]
    public void ChangedSignatureIsRejected()
    {
        byte[] signature = Convert.FromBase64String(FixtureSignature);
        signature[0] ^= 0x80;
        Assert.False(SignedUpdates.VerifySignature(Encoding.UTF8.GetBytes("War of Dawn signature regression\n"), signature));
    }

    [Theory]
    [InlineData("http://example.com/version")]
    [InlineData("file:///C:/version")]
    [InlineData("https://user:password@example.com/version")]
    [InlineData("/version")]
    public void InsecureUpdateLocationsAreRejected(string url)
        => Assert.Throws<InvalidDataException>(() => SignedUpdates.RequireHttps(url));

    [Fact]
    public void HttpsUpdateLocationsAreAccepted()
        => SignedUpdates.RequireHttps("https://1.13.193.56/version");

    [Theory]
    [InlineData("../outside.exe")]
    [InlineData("C:/outside.exe")]
    [InlineData("Resources/file:stream")]
    public void EscapingOrAlternateStreamPathsAreRejected(string path)
        => Assert.Throws<InvalidDataException>(() => SignedUpdates.ValidateRelativePath(path, Path.GetTempPath()));

    [Fact]
    public void PathsInsideTheGameDirectoryAreAccepted()
        => SignedUpdates.ValidateRelativePath("Resources/clientdx.exe", Path.GetTempPath());

    [Fact]
    public void SignedClientRevisionCanAdvanceWithoutChangingTheGameVersion()
    {
        string installedPath = Path.GetTempFileName();
        string remotePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(installedPath, "[DTA]\nVersion=R1.0.3\n[Security]\nSequence=10\n");
            File.WriteAllText(remotePath, "[DTA]\nVersion=R1.0.3\n[Security]\nSequence=11\nValidUntil=" + DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds());
            var remote = new IniFile(remotePath);
            SignedUpdates.ValidateManifest(remote, installedPath);
            Assert.True(SignedUpdates.IsNewRelease(remote, installedPath));
        }
        finally
        {
            File.Delete(installedPath);
            File.Delete(remotePath);
        }
    }

    [Theory]
    [InlineData(9, 3600)]
    [InlineData(11, -3600)]
    public void OldOrExpiredManifestsAreRejected(long sequence, int validForSeconds)
    {
        string installedPath = Path.GetTempFileName();
        string remotePath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(installedPath, "[Security]\nSequence=10\n");
            File.WriteAllText(remotePath, "[Security]\nSequence=" + sequence + "\nValidUntil=" + DateTimeOffset.UtcNow.AddSeconds(validForSeconds).ToUnixTimeSeconds());
            Assert.Throws<InvalidDataException>(() => SignedUpdates.ValidateManifest(new IniFile(remotePath), installedPath));
        }
        finally
        {
            File.Delete(installedPath);
            File.Delete(remotePath);
        }
    }
}
