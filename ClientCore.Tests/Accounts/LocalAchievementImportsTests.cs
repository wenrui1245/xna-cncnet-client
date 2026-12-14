using System;
using System.IO;
using ClientCore.Achievements;
using Xunit;

namespace ClientCore.Tests.Accounts;

public class LocalAchievementImportsTests
{
    [Fact]
    public void AnonymousProgressIsClaimedOnceAndAccountRecordsArePreserved()
    {
        string root = Path.Combine(Path.GetTempPath(), "wod-import-" + Guid.NewGuid().ToString("N"));
        var catalog = AchievementCatalog.Disabled;
        string local = catalog.WithProfile("local").GetRecordPath(root, catalog.File);
        string account = catalog.WithProfile("account-42").GetRecordPath(root, catalog.File);
        Directory.CreateDirectory(Path.GetDirectoryName(local)!);
        Directory.CreateDirectory(Path.GetDirectoryName(account)!);
        File.WriteAllText(local, "anonymous receipts");
        File.WriteAllText(account, "existing account records");
        try
        {
            Assert.Empty(LocalAchievementImports.Claim(root, catalog, "account-42", false));
            Assert.True(File.Exists(local));
            var imports = LocalAchievementImports.Claim(root, catalog, "account-42", true);
            Assert.Single(imports);
            Assert.False(File.Exists(local));
            Assert.Equal("anonymous receipts", File.ReadAllText(catalog.WithProfile(imports[0]).GetRecordPath(root, catalog.File)));
            Assert.Equal("existing account records", File.ReadAllText(account));
            Assert.Single(LocalAchievementImports.Claim(root, catalog, "account-42", true));
            Assert.Empty(LocalAchievementImports.Claim(root, catalog, "account-43", true));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
