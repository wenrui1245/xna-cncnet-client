#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ClientCore.Achievements
{
    public enum AchievementReadStatus
    {
        Success,
        Missing,
        Unavailable,
        Invalid,
        UnsupportedVersion
    }

    public sealed class AchievementReadResult
    {
        public AchievementReadResult(AchievementReadStatus status, AchievementRecordDocument? document = null)
        {
            Status = status;
            Document = document;
        }

        public AchievementReadStatus Status { get; }
        public AchievementRecordDocument? Document { get; }
    }

    /// <summary>Case-sensitive, read-only view of the engine's schema 1 records.</summary>
    public sealed class AchievementRecordDocument
    {
        private readonly Dictionary<string, Dictionary<string, string>> sections;

        internal AchievementRecordDocument(Dictionary<string, Dictionary<string, string>> sections)
        {
            this.sections = sections;
        }

        public bool Contains(string section, string key) =>
            sections.TryGetValue(section, out var fields) && fields.ContainsKey(key);

        public IEnumerable<KeyValuePair<string, IReadOnlyDictionary<string, string>>> GetSections(string prefix)
        {
            foreach (var section in sections)
                if (section.Key.StartsWith(prefix, StringComparison.Ordinal))
                    yield return new KeyValuePair<string, IReadOnlyDictionary<string, string>>(section.Key,
                        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(section.Value));
        }

        /// <summary>Missing counters are zero; malformed counters are rejected.</summary>
        public bool TryGetInt64(string section, string key, out long value)
        {
            value = 0;

            return !sections.TryGetValue(section, out var fields) || !fields.TryGetValue(key, out string? text) ||
                long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }
    }

    public static class AchievementRecordReader
    {
        private const int MaximumBytes = 16 * 1024 * 1024;

        public static AchievementReadResult Read(string path)
        {
            try
            {
                // The engine replaces files atomically. Never hold a handle that prevents replacement.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);

                if (stream.Length > MaximumBytes)
                    return new AchievementReadResult(AchievementReadStatus.Invalid);

                byte[] bytes = new byte[(int)stream.Length];
                int offset = 0;

                while (offset < bytes.Length)
                {
                    int read = stream.Read(bytes, offset, bytes.Length - offset);

                    if (read == 0)
                        return new AchievementReadResult(AchievementReadStatus.Invalid);

                    offset += read;
                }

                if (stream.ReadByte() != -1)
                    return new AchievementReadResult(AchievementReadStatus.Invalid);

                int bomLength = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
                string text = new UTF8Encoding(false, true).GetString(bytes, bomLength, bytes.Length - bomLength);

                return Parse(text);
            }
            catch (FileNotFoundException)
            {
                return new AchievementReadResult(AchievementReadStatus.Missing);
            }
            catch (DirectoryNotFoundException)
            {
                return new AchievementReadResult(AchievementReadStatus.Missing);
            }
            catch (DecoderFallbackException)
            {
                return new AchievementReadResult(AchievementReadStatus.Invalid);
            }
            catch (IOException)
            {
                return new AchievementReadResult(AchievementReadStatus.Unavailable);
            }
            catch (UnauthorizedAccessException)
            {
                return new AchievementReadResult(AchievementReadStatus.Unavailable);
            }
        }

        private static AchievementReadResult Parse(string text)
        {
            var invalid = new AchievementReadResult(AchievementReadStatus.Invalid);

            if (text.IndexOf('\0') >= 0)
                return invalid;

            var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            Dictionary<string, string>? currentSection = null;
            using var reader = new StringReader(text);
            string? line;

            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim();

                if (line.Length == 0 || line[0] == ';')
                    continue;

                if (line[0] == '[' && line[line.Length - 1] == ']')
                {
                    string name = line.Substring(1, line.Length - 2);

                    if (!AchievementCatalog.IsIdentifier(name, 240))
                        return invalid;

                    if (!sections.TryGetValue(name, out currentSection))
                    {
                        currentSection = new Dictionary<string, string>(StringComparer.Ordinal);
                        sections.Add(name, currentSection);
                    }

                    continue;
                }

                int equals = line.IndexOf('=');

                if (currentSection == null || equals <= 0)
                    return invalid;

                string key = line.Substring(0, equals).Trim();
                string value = line.Substring(equals + 1).Trim();

                if (!AchievementCatalog.IsIdentifier(key, 240) || value.Length > 4096 || currentSection.ContainsKey(key))
                    return invalid;

                currentSection.Add(key, value);
            }

            var document = new AchievementRecordDocument(sections);

            if (!document.Contains("__Format", "Version") || !document.TryGetInt64("__Format", "Version", out long version))
                return invalid;

            return version == 1 ? new AchievementReadResult(AchievementReadStatus.Success, document) :
                new AchievementReadResult(AchievementReadStatus.UnsupportedVersion);
        }
    }
}
