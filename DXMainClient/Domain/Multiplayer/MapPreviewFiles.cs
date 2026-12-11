using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

using ClientCore;

using Rampastring.Tools;

using SixLabors.ImageSharp;

namespace DTAClient.Domain.Multiplayer;

internal static class MapPreviewFiles
{
    private const string MapsFolder = "Maps";
    private const string AliasFile = "PreviewAliases.json";

    private static readonly Lazy<Dictionary<string, string>> aliases = new(LoadAliases);

    public static string Find(string pngPath) =>
        ExistingPaths(pngPath).FirstOrDefault();

    public static Image TryLoad(string pngPath)
    {
        foreach (string path in ExistingPaths(pngPath))
        {
            try
            {
                return Image.Load(SafePath.CombineFilePath(ProgramConstants.GamePath, path));
            }
            catch (Exception ex) when (ex is IOException or ImageFormatException or UnauthorizedAccessException or NotSupportedException)
            {
                Logger.Log($"Failed to decode map preview {path}: {ex.Message}");
            }
        }

        return null;
    }

    private static IEnumerable<string> ExistingPaths(string pngPath)
    {
        if (string.IsNullOrWhiteSpace(pngPath))
            yield break;

        string webpPath = Path.ChangeExtension(pngPath, ".webp");
        if (Exists(webpPath))
            yield return webpPath;

        string normalized = webpPath.Replace('\\', '/');
        const string prefix = MapsFolder + "/";
        if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            aliases.Value.TryGetValue(normalized[prefix.Length..], out string alias) &&
            Exists(alias))
        {
            yield return alias;
        }

        if (Exists(pngPath))
            yield return pngPath;
    }

    private static bool Exists(string path) =>
        File.Exists(SafePath.CombineFilePath(ProgramConstants.GamePath, path));

    private static Dictionary<string, string> LoadAliases()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string file = SafePath.CombineFilePath(ProgramConstants.GamePath, MapsFolder, AliasFile);
        if (!File.Exists(file))
            return result;

        try
        {
            var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file));
            if (entries == null)
                return result;

            foreach (var entry in entries)
            {
                if (IsRelativeWebpPath(entry.Key) && IsRelativeWebpPath(entry.Value) &&
                    !string.Equals(entry.Key, entry.Value, StringComparison.OrdinalIgnoreCase))
                {
                    result[entry.Key] = SafePath.CombineFilePath(MapsFolder, entry.Value);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Logger.Log($"Failed to read map preview aliases: {ex.Message}");
        }

        return result;
    }

    private static bool IsRelativeWebpPath(string path) =>
        path != null && path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) &&
        path.IndexOfAny(['\\', ':', '\0']) < 0 &&
        path.Split('/').All(segment => segment.Length > 0 && segment != "." && segment != "..");
}
