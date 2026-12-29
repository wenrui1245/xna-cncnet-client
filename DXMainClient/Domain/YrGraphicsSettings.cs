#nullable enable
using System;
using System.IO;
using Rampastring.Tools;

namespace DTAClient.Domain
{
    internal enum YrRenderMode
    {
        Auto,
        CPU,
        GPU
    }

    internal enum YrColorPrecision
    {
        Auto,
        RGB565,
        RGB888
    }

    /// <summary>Native battlefield rendering preferences for the x64 YR engine.</summary>
    internal static class YrGraphicsSettings
    {
        private const string Section = "Video";

        public static bool IsNativeEngine(string executable)
            => string.Equals(Path.GetFileName(executable), "gamemd_x64.exe", StringComparison.OrdinalIgnoreCase);

        public static YrRenderMode ReadRenderMode(IniFile ini)
            => ini.GetStringValue(Section, "Renderer", string.Empty).Trim().ToUpperInvariant() switch
            {
                "CPU" => YrRenderMode.CPU,
                "GPU" => YrRenderMode.GPU,
                _ => YrRenderMode.Auto
            };

        public static YrColorPrecision ReadColorPrecision(IniFile ini)
        {
            // INIClass::Get_Bool checks the initial character. An unset value inherits the mod's rules.
            string value = ini.GetStringValue(Section, "UseRGB888", string.Empty).Trim();

            return (value.Length == 0 ? '\0' : char.ToUpperInvariant(value[0])) switch
            {
                '1' or 'Y' or 'T' => YrColorPrecision.RGB888,
                '0' or 'N' or 'F' => YrColorPrecision.RGB565,
                _ => YrColorPrecision.Auto
            };
        }

        public static void Save(IniFile ini, YrRenderMode mode, YrColorPrecision precision)
        {
            ini.SetStringValue(Section, "Renderer", mode.ToString());

            if (precision == YrColorPrecision.Auto)
                ini.GetSection(Section)?.RemoveKey("UseRGB888");
            else
                ini.SetStringValue(Section, "UseRGB888", precision == YrColorPrecision.RGB888 ? "yes" : "no");
        }
    }
}
