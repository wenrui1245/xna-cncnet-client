using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClientCore.Achievements;

/// <summary>Claims anonymous records for one account without overwriting engine records.</summary>
public static class LocalAchievementImports
{
    public static IReadOnlyList<string> Claim(string gamePath, AchievementCatalog catalog, string accountProfile, bool claimPending)
    {
        if (!Regex.IsMatch(accountProfile, @"\Aaccount-[1-9][0-9]*\z"))
            throw new ArgumentException("An account profile is required.", nameof(accountProfile));
        string local = Path.GetDirectoryName(catalog.WithProfile("local").GetRecordPath(gamePath, catalog.File));
        string target = Path.GetDirectoryName(catalog.WithProfile(accountProfile).GetRecordPath(gamePath, catalog.File));
        CheckPath(gamePath, local);
        CheckPath(gamePath, target);
        if (claimPending && Directory.Exists(local) && Directory.EnumerateFileSystemEntries(local).Any())
        {
            Directory.CreateDirectory(target);
            Directory.Move(local, Path.Combine(target, "imported-local-" + Guid.NewGuid().ToString("N")));
        }
        if (!Directory.Exists(target))
            return Array.Empty<string>();
        var profiles = new List<string>();
        foreach (string directory in Directory.EnumerateDirectories(target, "imported-local-*"))
        {
            CheckPath(gamePath, directory);
            profiles.Add(accountProfile + "/" + Path.GetFileName(directory));
        }
        return profiles;
    }

    private static void CheckPath(string gamePath, string path)
    {
        string root = Path.GetFullPath(gamePath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Achievement import path is outside the game directory.");
        for (string part = path; part != null && part.Length >= root.Length; part = Path.GetDirectoryName(part))
            if ((File.Exists(part) || Directory.Exists(part)) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Achievement imports cannot follow directory links.");
    }
}
