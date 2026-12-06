#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ClientCore.Achievements
{
    public sealed class AchievementState
    {
        internal AchievementState(AchievementDefinition definition, bool unlocked, long progress, long? record, long? completedAt = null)
        {
            Definition = definition;
            Unlocked = unlocked;
            Progress = progress;
            Record = record;
            CompletedAt = completedAt;
        }

        public AchievementDefinition Definition { get; }
        public bool Unlocked { get; }
        public long Progress { get; }
        public long? Record { get; }
        public long? CompletedAt { get; }
    }

    public sealed class AchievementSnapshot
    {
        internal AchievementSnapshot(AchievementReadStatus status, IReadOnlyList<AchievementState> states)
        {
            Status = status;
            States = states;
        }

        public AchievementReadStatus Status { get; }
        public IReadOnlyList<AchievementState> States { get; }
    }

    public sealed class AchievementGameSession
    {
        internal AchievementGameSession(IEnumerable<string> unlocked)
        {
            UnlockedBefore = new HashSet<string>(unlocked, StringComparer.Ordinal);
        }

        internal HashSet<string> UnlockedBefore { get; }
        internal bool Completed { get; set; }
    }

    /// <summary>Reads local records and compares pre-game/post-game unlocks. Never awards or writes achievements.</summary>
    public sealed class AchievementManager
    {
        private readonly object sync = new object();
        private readonly string gamePath;
        private readonly AchievementCatalog catalog;
        private AchievementSnapshot snapshot;
        private readonly HashSet<string> announced = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> cloudUnlocked = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> cloudDates = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> cloudProgress = new Dictionary<string, long>(StringComparer.Ordinal);

        public void MergeCloudState(IReadOnlyDictionary<string, long> dates, IReadOnlyDictionary<string, long> progress)
        {
            lock (sync)
            {
                foreach (var entry in dates)
                    cloudDates[entry.Key] = entry.Value;

                foreach (var entry in progress)
                    cloudProgress[entry.Key] = entry.Value;

                MergeCloudUnlocks(dates.Keys);
            }
        }

        public IReadOnlyList<Dictionary<string, string>> ReadMatches()
        {
            lock (sync)
            {
                string path = catalog.GetRecordPath(gamePath, catalog.File);
                if (HasReparsePoint(path))
                    return Array.Empty<Dictionary<string, string>>();

                AchievementReadResult result = AchievementRecordReader.Read(path);

                return result.Document?.GetSections("__Match.")
                    .Select(section => section.Value.ToDictionary(entry => entry.Key, entry => entry.Value))
                    .Where(fields => fields.TryGetValue("Timestamp", out string? date) && long.TryParse(date, out long value) && value > 0)
                    .OrderBy(fields => fields.TryGetValue("Timestamp", out string? date) && long.TryParse(date, out long value) ? value : 0)
                    .ToArray() ?? Array.Empty<Dictionary<string, string>>();
            }
        }

        private AchievementState WithCloud(AchievementState state)
        {
            long? date = state.CompletedAt;
            if (cloudDates.TryGetValue(state.Definition.Id, out long cloudDate) && cloudDate > 0 && cloudDate <= 253402300799)
                date = date.HasValue ? Math.Min(date.Value, cloudDate) : cloudDate;

            long progress = cloudProgress.TryGetValue(state.Definition.ProgressKey, out long count)
                ? Math.Max(state.Progress, count) : state.Progress;

            return new AchievementState(state.Definition, state.Unlocked || cloudUnlocked.Contains(state.Definition.Id),
                progress, state.Record, date);
        }

        /// <summary>Merges cloud unlocks for this manager's account without writing engine files.</summary>
        public void MergeCloudUnlocks(IEnumerable<string> ids)
        {
            lock (sync)
            {
                cloudUnlocked.UnionWith(ids.Where(id => catalog.Definitions.Any(definition => definition.Id == id)));
                snapshot = new AchievementSnapshot(snapshot.Status, snapshot.States.Select(WithCloud).ToArray());
            }
        }

        public AchievementManager(string gamePath, AchievementCatalog catalog)
        {
            this.gamePath = Path.GetFullPath(gamePath);
            this.catalog = catalog;
            snapshot = new AchievementSnapshot(AchievementReadStatus.Missing,
                catalog.Definitions.Select(definition => new AchievementState(definition, false, 0, null)).ToArray());
        }

        public bool Enabled => catalog.Enabled && catalog.Definitions.Count > 0;

        public AchievementSnapshot Snapshot
        {
            get
            {
                lock (sync)
                    return snapshot;
            }
        }

        public bool Refresh()
        {
            lock (sync)
            {
                var files = new Dictionary<string, AchievementReadResult>(StringComparer.Ordinal);

                foreach (string file in catalog.Definitions.Select(definition => definition.File).Append(catalog.File).Distinct())
                {
                    string path = catalog.GetRecordPath(gamePath, file);
                    AchievementReadResult result = HasReparsePoint(path)
                        ? new AchievementReadResult(AchievementReadStatus.Invalid)
                        : AchievementRecordReader.Read(path);

                    if (result.Status != AchievementReadStatus.Success && result.Status != AchievementReadStatus.Missing)
                        return KeepPrevious(result.Status);

                    files.Add(file, result);
                }

                var states = new List<AchievementState>();

                foreach (AchievementDefinition definition in catalog.Definitions)
                {
                    AchievementRecordDocument? document = files[definition.File].Document;

                    if (document == null)
                    {
                        states.Add(snapshot.States.First(state => state.Definition.Id == definition.Id));
                        continue;
                    }

                    long unlocked = 0;
                    long progress = 0;
                    long record = 0;

                    if (!document.TryGetInt64(definition.Section, definition.Key, out unlocked) ||
                        (definition.ProgressKey.Length > 0 && !document.TryGetInt64(definition.ProgressSection, definition.ProgressKey, out progress)) ||
                        (definition.RecordKey.Length > 0 && !document.TryGetInt64(definition.RecordSection, definition.RecordKey, out record)))
                        return KeepPrevious(AchievementReadStatus.Invalid);

                    bool hasRecord = document.Contains(definition.RecordSection, definition.RecordKey);
                    if (!document.TryGetInt64("UnlockedAt", definition.Section + "." + definition.Key, out long completedAt))
                        return KeepPrevious(AchievementReadStatus.Invalid);

                    if (completedAt < 0 || completedAt > 253402300799)
                        return KeepPrevious(AchievementReadStatus.Invalid);

                    states.Add(WithCloud(new AchievementState(definition, unlocked == 1,
                        progress, hasRecord ? record : null, completedAt > 0 ? completedAt : null)));
                }

                AchievementReadStatus status = files.Values.Any(file => file.Status == AchievementReadStatus.Success)
                    ? AchievementReadStatus.Success : AchievementReadStatus.Missing;

                // A temporarily missing file must not erase progress already displayed in this session.
                snapshot = new AchievementSnapshot(status, status == AchievementReadStatus.Missing ? snapshot.States : states.AsReadOnly());

                return true;
            }
        }

        public AchievementGameSession? BeginGame()
        {
            lock (sync)
            {
                return Refresh()
                    ? new AchievementGameSession(snapshot.States.Where(state => state.Unlocked).Select(state => state.Definition.Id))
                    : null;
            }
        }

        public IReadOnlyList<AchievementState> EndGame(AchievementGameSession? session)
        {
            lock (sync)
            {
                if (session == null)
                {
                    Refresh();

                    return Array.Empty<AchievementState>();
                }

                if (session.Completed)
                    return Array.Empty<AchievementState>();

                session.Completed = true;

                if (!Refresh() || snapshot.Status != AchievementReadStatus.Success)
                    return Array.Empty<AchievementState>();

                return snapshot.States.Where(state => state.Unlocked && !session.UnlockedBefore.Contains(state.Definition.Id) &&
                    announced.Add(state.Definition.Id)).ToArray();
            }
        }

        private bool KeepPrevious(AchievementReadStatus status)
        {
            snapshot = new AchievementSnapshot(status, snapshot.States);

            return false;
        }

        private bool HasReparsePoint(string path)
        {
            try
            {
                for (string? current = path; current != null && current.Length > gamePath.Length; current = Path.GetDirectoryName(current))
                {
                    if ((System.IO.File.Exists(current) || Directory.Exists(current)) &&
                        (System.IO.File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        return true;
                }

                return false;
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
    }
}
