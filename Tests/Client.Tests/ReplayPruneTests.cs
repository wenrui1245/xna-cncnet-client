#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using DTAClient.Domain;

using Xunit;

namespace Client.Tests;

/// <summary>
/// Tests for <see cref="ReplayManager.ComputeReplaysToPrune"/>, which decides
/// which replays the automatic cleanup deletes to satisfy count and size limits.
/// </summary>
public sealed class ReplayPruneTests : IDisposable
{
    /// <summary>Stands in for the replay extension; the tests must not touch ReplayManager's
    /// configuration-backed static members, which require an installed game folder.</summary>
    private const string TestReplayExtension = "rep";

    private readonly List<FileInfo> createdFiles = new();

    private readonly List<string> protectedNames = new();

    public void Dispose()
    {
        foreach (FileInfo file in createdFiles)
        {
            try
            {
                file.Delete();
            }
            catch
            {
                // Cleanup is best-effort; leftover temp files are harmless.
            }
        }
    }

    /// <summary>Creates a temp file with the given content length, named like a replay, newest last.</summary>
    private FileInfo CreateFile(int index, int length)
    {
        string path = Path.Combine(Path.GetTempPath(),
            $"replay_prune_test_{index:D3}.{TestReplayExtension}");

        File.WriteAllBytes(path, new byte[length]);

        var file = new FileInfo(path);

        // File system timestamps have coarse granularity, so set explicit
        // timestamps: a higher index means an older replay.
        file.LastWriteTimeUtc = DateTime.UtcNow.AddMinutes(-index - 1);

        createdFiles.Add(file);
        return file;
    }

    /// <summary>Creates test replays ordered from newest to oldest.</summary>
    private List<FileInfo> CreateReplays(params int[] lengths)
    {
        List<FileInfo> files = lengths.Select((length, index) => CreateFile(index, length)).ToList();

        // Newest first, as ReplayManager.Prune() orders them.
        return files.OrderByDescending(file => file.LastWriteTimeUtc)
            .ThenBy(file => file.Name, StringComparer.Ordinal)
            .ToList();
    }

    private long SizeMB(int megabytes) => megabytes * 1024L * 1024L;

    [Fact]
    public void NoLimits_DeletesNothing()
    {
        List<FileInfo> files = CreateReplays(1, 1, 1);

        Assert.Empty(ReplayManager.ComputeReplaysToPrune(files, 0, 0, protectedNames));
    }

    [Fact]
    public void WithinLimits_DeletesNothing()
    {
        List<FileInfo> files = CreateReplays(10, 10, 10);

        Assert.Empty(ReplayManager.ComputeReplaysToPrune(files, 3, SizeMB(1), protectedNames));
    }

    [Fact]
    public void CountLimit_DeletesOldest()
    {
        List<FileInfo> files = CreateReplays(1, 1, 1, 1, 1);

        List<FileInfo> toPrune = ReplayManager.ComputeReplaysToPrune(files, 2, 0, protectedNames);

        // 5 replays with a limit of 2: the three oldest are deleted; the newest is kept.
        // The returned list is ordered from the oldest replay to the newest.
        Assert.Equal(3, toPrune.Count);
        Assert.Equal(files[4].Name, toPrune[0].Name);
        Assert.Equal(files[3].Name, toPrune[1].Name);
        Assert.Equal(files[2].Name, toPrune[2].Name);
        Assert.DoesNotContain(toPrune, file => file.Name == files[0].Name);
    }

    [Fact]
    public void SizeLimit_DeletesOldestUntilUnderLimit()
    {
        // 4 replays of 2 MB each, limit 5 MB: two oldest are deleted (4 MB kept).
        List<FileInfo> files = CreateReplays(2 * 1024 * 1024, 2 * 1024 * 1024,
            2 * 1024 * 1024, 2 * 1024 * 1024);

        List<FileInfo> toPrune = ReplayManager.ComputeReplaysToPrune(files, 0, SizeMB(5), protectedNames);

        Assert.Equal(2, toPrune.Count);
        Assert.Equal(files[3].Name, toPrune[0].Name);
        Assert.Equal(files[2].Name, toPrune[1].Name);
    }

    [Fact]
    public void ProtectedReplays_AreNeverDeleted()
    {
        List<FileInfo> files = CreateReplays(1, 1, 1, 1);

        protectedNames.Add(files[3].Name);
        protectedNames.Add(files[2].Name);

        List<FileInfo> toPrune = ReplayManager.ComputeReplaysToPrune(files, 2, 0, protectedNames);

        // The two oldest replays are protected, so only the third one is deleted;
        // the newest is always kept, and the limit is exceeded because of the protected replays.
        Assert.Single(toPrune);
        Assert.Equal(files[1].Name, toPrune[0].Name);
        Assert.DoesNotContain(toPrune, file => file.Name == files[2].Name);
        Assert.DoesNotContain(toPrune, file => file.Name == files[3].Name);
        Assert.DoesNotContain(toPrune, file => file.Name == files[0].Name);
    }

    [Fact]
    public void AllProtected_DeletesNothing()
    {
        List<FileInfo> files = CreateReplays(1, 1, 1);

        foreach (FileInfo file in files)
            protectedNames.Add(file.Name);

        Assert.Empty(ReplayManager.ComputeReplaysToPrune(files, 1, SizeMB(1), protectedNames));
    }

    [Fact]
    public void NewestReplay_IsAlwaysKept_EvenOverSizeLimit()
    {
        // One giant newest replay; it must be kept despite exceeding the size limit.
        List<FileInfo> files = CreateReplays(10 * 1024 * 1024);

        Assert.Empty(ReplayManager.ComputeReplaysToPrune(files, 0, SizeMB(1), protectedNames));
    }

    [Fact]
    public void Protection_IsCaseInsensitive()
    {
        List<FileInfo> files = CreateReplays(1, 1, 1);

        protectedNames.Add(files[1].Name.ToUpperInvariant());

        List<FileInfo> toPrune = ReplayManager.ComputeReplaysToPrune(files, 2, 0, protectedNames);

        Assert.DoesNotContain(toPrune, file => string.Equals(file.Name, files[1].Name, StringComparison.OrdinalIgnoreCase));
    }
}
