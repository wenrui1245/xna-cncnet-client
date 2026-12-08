using System;
using System.Collections.Generic;
using System.Linq;
using ClientCore;

namespace DTAClient.Domain
{
    internal static class YrSimdSettings
    {
        private const string Section = "Debug";
        private const string Key = "MaxSimdLevel";
        public const string DefaultLevel = "AVX2";

        public static IReadOnlyList<string> Levels { get; } =
            Array.AsReadOnly(new[] { "Vanilla", "Scalar", "SSE2", DefaultLevel, "AVX512" });

        // The bundled YR-SIMD plugin reads the same RA2MD.ini that WoD uses for settings.
        public static bool IsAvailable =>
            string.Equals(ClientConfiguration.Instance.LocalGame, "WOD", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(ClientConfiguration.Instance.SettingsIniName, "RA2MD.ini", StringComparison.OrdinalIgnoreCase);

        public static string Read(UserINISettings settings)
            => Normalize(settings.GetValue(Section, Key, null));

        public static void Write(UserINISettings settings, string level)
            => settings.SetValue(Section, Key, Normalize(level));

        public static void EnsureDefault(UserINISettings settings)
        {
            if (!IsAvailable)
                return;

            string configured = settings.GetValue(Section, Key, null);
            string normalized = Normalize(configured);
            if (configured == normalized)
                return;

            Write(settings, normalized);
            settings.SaveSettings();
        }

        private static string Normalize(string level) =>
            Levels.FirstOrDefault(value => value.Equals(level?.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? DefaultLevel;
    }
}
