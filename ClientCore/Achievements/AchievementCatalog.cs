#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using Rampastring.Tools;

namespace ClientCore.Achievements
{
    public sealed class AchievementDefinition
    {
        internal AchievementDefinition(string id, IniSection section, string defaultFile)
        {
            Id = id;
            Name = section.GetStringValue("Name", id);
            Description = section.GetStringValue("Description", string.Empty).Replace("@", "\n");
            Icon = section.GetStringValue("Icon", string.Empty);
            Hidden = section.GetBooleanValue("Hidden", false);
            File = section.GetStringValue("File", defaultFile);
            Section = section.GetStringValue("Section", "Achievements");
            Key = section.GetStringValue("Key", id);
            ProgressSection = section.GetStringValue("ProgressSection", "Totals");
            ProgressKey = section.GetStringValue("ProgressKey", string.Empty);
            RecordSection = section.GetStringValue("RecordSection", "Records");
            RecordKey = section.GetStringValue("RecordKey", string.Empty);
            RecordFormat = section.GetStringValue("RecordFormat", "Number");

            if (!long.TryParse(section.GetStringValue("Target", "0"), NumberStyles.None,
                CultureInfo.InvariantCulture, out long target))
                throw new InvalidDataException("Invalid achievement target.");

            Target = target;

            if (!AchievementCatalog.IsIdentifier(id, 80) || !AchievementCatalog.IsIdentifier(Section, 80) ||
                !AchievementCatalog.IsIdentifier(Key, 80) || !AchievementCatalog.IsIdentifier(ProgressSection, 80) ||
                !AchievementCatalog.IsIdentifier(RecordSection, 80) ||
                (ProgressKey.Length > 0 && !AchievementCatalog.IsIdentifier(ProgressKey, 80)) ||
                (RecordKey.Length > 0 && !AchievementCatalog.IsIdentifier(RecordKey, 80)) ||
                (ProgressKey.Length > 0 && Target == 0) ||
                (RecordFormat != "Number" && RecordFormat != "Frames" && RecordFormat != "Seconds"))
                throw new InvalidDataException("Invalid achievement definition.");
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public string Icon { get; }
        public bool Hidden { get; }
        public string File { get; }
        public string Section { get; }
        public string Key { get; }
        public string ProgressSection { get; }
        public string ProgressKey { get; }
        public long Target { get; }
        public string RecordSection { get; }
        public string RecordKey { get; }
        public string RecordFormat { get; }
    }

    /// <summary>Client display metadata, kept separate from the engine's records and receipts.</summary>
    public sealed class AchievementCatalog
    {
        private AchievementCatalog(bool enabled, string directory, string modId, string profile,
            string file, IReadOnlyList<AchievementDefinition> definitions, bool cloudSync = false)
        {
            Enabled = enabled;
            Directory = directory;
            ModId = modId;
            Profile = profile;
            File = file;
            Definitions = definitions;
            CloudSync = cloudSync;
        }

        public bool Enabled { get; }
        public string Directory { get; }
        public string ModId { get; }
        public string Profile { get; }
        public string File { get; }
        public IReadOnlyList<AchievementDefinition> Definitions { get; }
        public bool CloudSync { get; }

        public AchievementCatalog WithProfile(string profile)
        {
            NormalizeRelativePath(Directory + "/" + ModId + "/" + profile, false);

            return new AchievementCatalog(Enabled, Directory, ModId, profile, File, Definitions, CloudSync);
        }

        public static AchievementCatalog Disabled { get; } = new AchievementCatalog(false,
            "Achievements", "Default", "Default", "records.ini", Array.Empty<AchievementDefinition>());

        public static AchievementCatalog Load(string path)
        {
            if (!System.IO.File.Exists(path))
                return Disabled;

            var ini = new IniFile(path, new UTF8Encoding(false, true), applyBaseIni: false);
            string directory = ini.GetStringValue("Settings", "Directory", "Achievements");
            string modId = ini.GetStringValue("Settings", "ModID", "Default");
            string profile = ini.GetStringValue("Settings", "Profile", "Default");
            string file = ini.GetStringValue("Settings", "File", "records.ini");

            if (!IsIdentifier(modId, 80) || !IsIdentifier(profile, 80))
                throw new InvalidDataException("Invalid achievement profile.");

            var definitions = new List<AchievementDefinition>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            IniSection? registry = ini.GetSection("Achievements");

            if (registry != null)
            {
                foreach (var entry in registry.Keys)
                {
                    string id = entry.Value.Trim();

                    if (!ids.Add(id) || definitions.Count >= 512)
                        throw new InvalidDataException("Duplicate or excessive achievement definitions.");

                    IniSection section = ini.GetSection(id) ?? throw new InvalidDataException("Missing achievement definition.");
                    definitions.Add(new AchievementDefinition(id, section, file));
                }
            }

            var catalog = new AchievementCatalog(ini.GetBooleanValue("Settings", "Enabled", false),
                directory, modId, profile, file, definitions.AsReadOnly(),
                ini.GetBooleanValue("Settings", "CloudSync", false));

            // Validate every configured path, including files which have not been created yet.
            NormalizeRelativePath(directory + "/" + modId + "/" + profile, false);

            foreach (string recordFile in definitions.Select(definition => definition.File).Append(file))
                NormalizeRelativePath(recordFile, true);

            return catalog;
        }

        public string GetRecordPath(string gamePath, string file)
        {
            string root = NormalizeRelativePath(Directory + "/" + ModId + "/" + Profile, false);
            string relativeFile = NormalizeRelativePath(file, true);

            return Path.Combine(gamePath, root.Replace('/', Path.DirectorySeparatorChar),
                relativeFile.Replace('/', Path.DirectorySeparatorChar));
        }

        private static string NormalizeRelativePath(string path, bool iniFile)
        {
            if (path.Length > 160 || (iniFile && (path.Length < 5 || !path.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))))
                throw new InvalidDataException("Invalid achievement record path.");

            string[] parts = path.Replace('\\', '/').Split('/');

            foreach (string part in parts)
            {
                string stem = part.Split('.')[0].ToUpperInvariant();

                if (!IsIdentifier(part, 80) || part.EndsWith(".", StringComparison.Ordinal) ||
                    stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                    (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] >= '0' && stem[3] <= '9'))
                    throw new InvalidDataException("Invalid achievement path component.");
            }

            return string.Join("/", parts).ToLowerInvariant();
        }

        internal static bool IsIdentifier(string value, int maximum)
        {
            return value.Length > 0 && value.Length <= maximum && value != "." && value != ".." &&
                value.All(character => (character >= 'A' && character <= 'Z') ||
                    (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9') ||
                    character == '_' || character == '.' || character == '-');
        }
    }
}
