#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using ClientCore;
using ClientCore.Extensions;
using ClientCore.Launch;

using ClientUpdater;

using Rampastring.Tools;

namespace DTAClient.Domain;

/// <summary>
/// Replay paths, naming, listing and pruning.
/// </summary>
public static class ReplayManager
{
    /// <summary>Maximum UTF-8 length of the timestamp and map name, as the spawner reads ReplayFileOut into a MAX_PATH byte buffer.</summary>
    private const int MaxRecordingBaseFileNameBytes = 180;

    public static bool IsSupported => ClientConfiguration.Instance.ReplaySupport;

    public static string DirectoryName => ClientConfiguration.Instance.ReplaysDirectory;

    public static string FileExtension => ClientConfiguration.Instance.ReplayFileExtension;

    public static string SearchPattern => "*." + FileExtension;

    /// <summary>Installed game package and version written to replay metadata.</summary>
    public static string GamePackageVersion
    {
        get
        {
            string gameVersion = string.IsNullOrWhiteSpace(Updater.GameVersion) ? "Unknown" : Updater.GameVersion;

            return $"{ClientConfiguration.Instance.LocalGame} {gameVersion}".Trim();
        }
    }

    public static DirectoryInfo GetReplayDirectory()
        => SafePath.GetDirectory(ProgramConstants.GamePath, DirectoryName);

    public static FileInfo GetReplayFile(string fileName)
        => SafePath.GetFile(ProgramConstants.GamePath, DirectoryName, fileName);

    public static string GetReplayFileRelativePath(string fileName)
        => SafePath.CombineFilePath(DirectoryName, fileName);

    /// <summary>
    /// Returns the replay recording settings for a launch, or null when replays are not supported.
    /// Records when the player's setting is on or an option layer enables recording, such as
    /// [ForcedSpawnIniOptions].
    /// </summary>
    public static ReplayRecording? CreateRecording(IEnumerable<SpawnOptionLayer> optionLayers, string mapName)
    {
        if (!IsSupported)
            return null;

        string? layerValue = SpawnOptionLayer.GetMergedValue(optionLayers, "EnableReplayRecording");
        bool record = UserINISettings.Instance.RecordReplays
            || Conversions.BooleanFromString(layerValue ?? string.Empty, false);

        if (!record)
            return new ReplayRecording { Enabled = false };

        return new ReplayRecording
        {
            Enabled = true,
            GamePackageVersion = GamePackageVersion,
            FileOut = BuildRecordingPath(mapName),
            FileHashes = ReplayFileHashes.CollectEntries(),
        };
    }

    public static string BuildRecordingPath(string mapName)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        string safeMapName = mapName.ToWin32FileName();

        string baseName = string.IsNullOrWhiteSpace(safeMapName)
            ? timestamp
            : timestamp + " " + safeMapName;

        baseName = baseName.TruncateToUtf8ByteLength(MaxRecordingBaseFileNameBytes).TrimEnd();

        string fileName = baseName + "." + FileExtension;

        int counter = 1;
        while (GetReplayFile(fileName).Exists)
        {
            fileName = $"{baseName} ({counter})." + FileExtension;
            counter++;
        }

        return GetReplayFileRelativePath(fileName);
    }

    /// <summary>Cached result for a replay file at a specific size and timestamp.</summary>
    private readonly struct CachedReplay
    {
        public CachedReplay(FileInfo file, YRReplayGame? replay)
        {
            length = file.Length;
            lastWriteTicks = file.LastWriteTimeUtc.Ticks;
            Replay = replay;
        }

        private readonly long length;
        private readonly long lastWriteTicks;

        /// <summary>Null when the file could not be parsed.</summary>
        public YRReplayGame? Replay { get; }

        public bool Matches(FileInfo file)
            => length == file.Length && lastWriteTicks == file.LastWriteTimeUtc.Ticks;
    }

    private static readonly Dictionary<string, CachedReplay> parsedReplays
        = new Dictionary<string, CachedReplay>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lists parseable replays newest first.</summary>
    public static List<YRReplayGame> List()
    {
        var replays = new List<YRReplayGame>();

        DirectoryInfo directory = GetReplayDirectory();
        if (!directory.Exists)
        {
            parsedReplays.Clear();
            return replays;
        }

        var presentFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (FileInfo file in directory.EnumerateFiles(SearchPattern, SearchOption.TopDirectoryOnly))
        {
            presentFiles.Add(file.Name);

            if (!parsedReplays.TryGetValue(file.Name, out CachedReplay cached) || !cached.Matches(file))
            {
                var parsed = new YRReplayGame(file.Name);
                cached = new CachedReplay(file, parsed.ParseInfo() ? parsed : null);
                parsedReplays[file.Name] = cached;
            }

            if (cached.Replay != null)
                replays.Add(cached.Replay);
        }

        DropDeletedFromCache(presentFiles);

        return replays.OrderByDescending(replay => replay.RecordedAt).ToList();
    }

    private static void DropDeletedFromCache(HashSet<string> presentFiles)
    {
        List<string> deleted = parsedReplays.Keys.Where(name => !presentFiles.Contains(name)).ToList();

        foreach (string name in deleted)
            parsedReplays.Remove(name);
    }

    public static bool HasReplayExtension(string path)
        => string.Equals(Path.GetExtension(path), "." + FileExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies a replay from elsewhere into the replay directory, which playback reads from.
    /// Returns its file name there, or null when it is not a readable replay.
    /// </summary>
    public static string? Import(string path)
    {
        try
        {
            var source = new FileInfo(path);
            if (!source.Exists || !HasReplayExtension(source.Name))
                return null;

            DirectoryInfo directory = GetReplayDirectory();
            char[] separators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

            if (string.Equals(source.DirectoryName?.TrimEnd(separators), directory.FullName.TrimEnd(separators),
                StringComparison.OrdinalIgnoreCase))
            {
                return new YRReplayGame(source.Name).ParseInfo() ? source.Name : null;
            }

            directory.Create();

            string baseName = Path.GetFileNameWithoutExtension(source.Name)
                .TruncateToUtf8ByteLength(MaxRecordingBaseFileNameBytes).TrimEnd();
            string fileName = baseName + "." + FileExtension;
            string? sourceHash = null;

            int counter = 1;
            FileInfo target;
            while ((target = GetReplayFile(fileName)).Exists)
            {
                if (target.Length == source.Length)
                {
                    sourceHash ??= Utilities.CalculateSHA1ForFile(source.FullName);
                    if (Utilities.CalculateSHA1ForFile(target.FullName) == sourceHash)
                        return new YRReplayGame(fileName).ParseInfo() ? fileName : null;
                }

                fileName = $"{baseName} ({counter})." + FileExtension;
                counter++;
            }

            source.CopyTo(target.FullName);

            if (!new YRReplayGame(fileName).ParseInfo())
            {
                target.Delete();
                return null;
            }

            Logger.Log($"ReplayManager: imported {source.FullName} as {fileName}");
            return fileName;
        }
        catch (Exception ex)
        {
            Logger.Log($"ReplayManager: could not import {path}: {ex.Message}");
            return null;
        }
    }

    public static bool Delete(YRReplayGame replay)
    {
        Logger.Log("Deleting replay " + replay.FileName);

        try
        {
            SafePath.DeleteFileIfExists(ProgramConstants.GamePath, DirectoryName, replay.FileName);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"ReplayManager: could not delete {replay.FileName}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Name of the file that stores protected replay file names, inside the replay directory.</summary>
    private const string ProtectedReplaysFileName = "protected.txt";

    private static HashSet<string> protectedReplays;

    /// <summary>Loads the set of protected replay file names (cached after the first read).</summary>
    private static HashSet<string> GetProtectedReplays()
    {
        if (protectedReplays != null)
            return protectedReplays;

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            FileInfo file = SafePath.GetFile(ProgramConstants.GamePath, DirectoryName, ProtectedReplaysFileName);

            if (file.Exists)
            {
                foreach (string line in File.ReadAllLines(file.FullName))
                {
                    string name = line.Trim();

                    if (name.Length > 0)
                        names.Add(name);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log("ReplayManager: could not load the protected replay list: " + ex.Message);
        }

        protectedReplays = names;
        return names;
    }

    /// <summary>Whether the given replay file is protected from automatic pruning.</summary>
    public static bool IsProtected(string fileName)
        => GetProtectedReplays().Contains(Path.GetFileName(fileName));

    /// <summary>
    /// Sets whether a replay file is protected from automatic pruning.
    /// Returns true when the change was persisted.
    /// </summary>
    public static bool SetProtected(string fileName, bool isProtected)
    {
        try
        {
            fileName = Path.GetFileName(fileName);

            var names = new HashSet<string>(GetProtectedReplays(), StringComparer.OrdinalIgnoreCase);

            if (isProtected)
                names.Add(fileName);
            else
                names.Remove(fileName);

            if (names.Count == 0)
            {
                SafePath.DeleteFileIfExists(ProgramConstants.GamePath, DirectoryName, ProtectedReplaysFileName);
            }
            else
            {
                FileInfo file = SafePath.GetFile(ProgramConstants.GamePath, DirectoryName, ProtectedReplaysFileName);
                File.WriteAllLines(file.FullName, names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            }

            protectedReplays = names;
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log($"ReplayManager: could not update protection of {fileName}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Applies replay count and size limits. Zero means unlimited. Protected replays are never deleted.</summary>
    /// <returns>The file names of the replays that were deleted.</returns>
    public static List<string> Prune()
    {
        var deletedReplays = new List<string>();

        if (!IsSupported)
            return deletedReplays;

        int maxCount = UserINISettings.Instance.MaxKeptReplays;
        int maxSizeMB = UserINISettings.Instance.MaxReplayFolderSizeMB;

        if (maxCount <= 0 && maxSizeMB <= 0)
            return deletedReplays;

        try
        {
            DirectoryInfo directory = GetReplayDirectory();
            if (!directory.Exists)
                return deletedReplays;

            List<FileInfo> files = directory
                .EnumerateFiles(SearchPattern, SearchOption.TopDirectoryOnly)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .ThenBy(file => file.Name, StringComparer.Ordinal)
                .ToList();

            long maxSizeBytes = maxSizeMB > 0 ? maxSizeMB * 1024L * 1024L : long.MaxValue;

            List<FileInfo> replaysToPrune = ComputeReplaysToPrune(files, maxCount, maxSizeBytes, GetProtectedReplays());

            foreach (FileInfo file in replaysToPrune)
            {
                try
                {
                    file.Delete();
                    deletedReplays.Add(file.Name);
                    Logger.Log($"ReplayManager: pruned {file.Name}");
                }
                catch (Exception ex)
                {
                    Logger.Log($"ReplayManager: could not delete {file.Name}: {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log("ReplayManager: pruning failed: " + ex.Message);
        }

        return deletedReplays;
    }

    /// <summary>
    /// Determines which replays to delete to satisfy the count and size limits,
    /// walking from the oldest replay towards the newest. The newest replay is
    /// always kept, even when it alone exceeds the size limit. Protected replays
    /// are skipped entirely and can cause the limits to be exceeded.
    /// </summary>
    /// <param name="files">Replay files ordered from newest to oldest.</param>
    /// <param name="maxCount">Maximum number of replays to keep; 0 means unlimited.</param>
    /// <param name="maxSizeBytes">Maximum total size of replays to keep; 0 means unlimited.</param>
    /// <param name="protectedNames">File names protected from pruning.</param>
    /// <returns>The files that should be deleted.</returns>
    public static List<FileInfo> ComputeReplaysToPrune(List<FileInfo> files, int maxCount,
        long maxSizeBytes, IReadOnlyCollection<string> protectedNames)
    {
        var replaysToPrune = new List<FileInfo>();

        var protectedSet = new HashSet<string>(
            protectedNames ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

        long maxSize = maxSizeBytes > 0 ? maxSizeBytes : long.MaxValue;
        long totalBytes = files.Sum(file => file.Length);
        int fileCount = files.Count;

        for (int i = files.Count - 1; i > 0; i--)
        {
            bool overCount = maxCount > 0 && fileCount > maxCount;
            bool overSize = totalBytes > maxSize;

            if (!overCount && !overSize)
                break;

            FileInfo file = files[i];

            if (protectedSet.Contains(file.Name))
                continue;

            replaysToPrune.Add(file);
            fileCount--;
            totalBytes -= file.Length;
        }

        return replaysToPrune;
    }

    public static void OpenDirectory()
    {
        try
        {
            DirectoryInfo directory = GetReplayDirectory();
            if (!directory.Exists)
                directory.Create();

            ProcessLauncher.OpenFolder(directory.FullName);
        }
        catch (Exception ex)
        {
            Logger.Log("ReplayManager: could not open the replay directory: " + ex.Message);
        }
    }
}