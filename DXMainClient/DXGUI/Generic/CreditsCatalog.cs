#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DTAClient.DXGUI.Generic;

internal enum CreditGroup { Team, Supporters, Testing, Voxels, Sprites, Maps, Other, Platforms }
internal enum CreditKind { Other, Public, Private }

internal sealed class CreditEntry
{
    public CreditGroup Group { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? NameEn { get; set; }
    public List<CreditItem> Items { get; set; } = new();
}

internal sealed class CreditItem
{
    public string Zh { get; set; } = string.Empty;
    public string? En { get; set; }
    public CreditKind Kind { get; set; }
    public string? Url { get; set; }
}

internal sealed class CreditsCatalog
{
    public const string Extension = ".wodcredits";
    private const int MaxBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    [JsonRequired]
    public int Version { get; set; } = 1;
    [JsonRequired]
    public List<CreditEntry> Entries { get; set; } = new();

    public static string InstalledPath(string resources) => Path.Combine(resources, "Credits" + Extension);

    public static CreditsCatalog ReadBuiltIn()
    {
        using Stream stream = typeof(CreditsCatalog).Assembly.GetManifestResourceStream("DTAClient.CreditsAssets.credits.json")
            ?? throw new InvalidOperationException("The built-in credits are missing.");
        return Read(stream);
    }

    public static CreditsCatalog Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return Read(stream);
    }

    private static CreditsCatalog Read(Stream stream)
    {
        if (stream.Length > MaxBytes)
            throw new InvalidDataException("The credits file is too large.");
        CreditsCatalog catalog = JsonSerializer.Deserialize<CreditsCatalog>(stream, Options)
            ?? throw new InvalidDataException("The credits file is empty.");
        catalog.Validate();
        return catalog;
    }

    public void Write(string path)
    {
        Validate();
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(this, Options);
        if (data.Length > MaxBytes)
            throw new InvalidDataException("The credits file is too large.");

        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, data);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public static bool TryGetWebLink(string? value, out Uri? uri)
    {
        if (!string.IsNullOrWhiteSpace(value) && Uri.TryCreate(value.Trim(), UriKind.Absolute, out uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
            uri.Host.Length > 0 && uri.UserInfo.Length == 0)
            return true;

        uri = null;
        return false;
    }

    private void Validate()
    {
        if (Version != 1 || Entries == null)
            throw new InvalidDataException("The credits file format is unsupported.");

        foreach (CreditEntry entry in Entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.Name) || entry.Items == null || entry.Items.Count == 0)
                throw new InvalidDataException("Each contributor must have a name and at least one credit item.");
            foreach (CreditItem item in entry.Items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Zh))
                    throw new InvalidDataException($"A credit item for {entry.Name} is missing Chinese text.");
                if (!string.IsNullOrWhiteSpace(item.Url) && !TryGetWebLink(item.Url, out _))
                    throw new InvalidDataException($"A link for {entry.Name} must be an HTTP or HTTPS address.");
            }
        }
    }
}
