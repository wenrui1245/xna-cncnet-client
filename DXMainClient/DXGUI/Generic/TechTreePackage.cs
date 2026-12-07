#nullable enable

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace DTAClient.DXGUI.Generic;

internal sealed record TechTreePackage(TechTreeCatalog Catalog, byte[] Icons, byte[] Identities)
{
    public const string Extension = ".wodtechtree";
    public const string InstalledFile = "Custom" + Extension;
    public const int IconWidth = 80;
    public const int IconHeight = 60;
    public const int IconColumns = 16;
    public const int IdentityWidth = 192;
    public const int IdentityHeight = 112;
    public const int IdentityColumns = 4;
    public const int MaxIconRows = 34;
    public const int MaxIdentityRows = 8;

    private const string CatalogFile = "tree-v1.json";
    private const string IconsFile = "icons.png";
    private const string IdentitiesFile = "identities.png";
    private const int MaxCatalogBytes = 4 * 1024 * 1024;
    private const int MaxAtlasBytes = 16 * 1024 * 1024;

    public static string InstalledPath(string resources) =>
        Path.Combine(resources, "TechTree", InstalledFile);

    public static TechTreePackage Read(string path, TechTreeCatalog? builtIn = null)
    {
        using var file = File.OpenRead(path);
        Require(file.Length <= MaxCatalogBytes + 2L * MaxAtlasBytes + 4096, "The package is too large.");
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        Require(archive.Entries.Count == 3, "Expected a version 1 tech tree package.");

        byte[] json = ReadEntry(archive, CatalogFile, MaxCatalogBytes);
        var catalog = JsonSerializer.Deserialize<TechTreeCatalog>(json) ??
            throw new InvalidDataException("The package catalog is empty.");
        var package = new TechTreePackage(catalog, ReadEntry(archive, IconsFile, MaxAtlasBytes),
            ReadEntry(archive, IdentitiesFile, MaxAtlasBytes));
        package.Validate();
        catalog.Normalize(builtIn);
        return package;
    }

    public void Write(string path)
    {
        Validate();
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(Catalog);
        Require(json.Length <= MaxCatalogBytes, "The package catalog is too large.");
        string destination = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                WriteEntry(archive, CatalogFile, json, CompressionLevel.Optimal);
                WriteEntry(archive, IconsFile, Icons, CompressionLevel.NoCompression);
                WriteEntry(archive, IdentitiesFile, Identities, CompressionLevel.NoCompression);
            }

            if (File.Exists(destination))
                File.Replace(temporary, destination, null);
            else
                File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public void Validate()
    {
        int iconSlots = ReadAtlasSlots(Icons, IconWidth * IconColumns, IconHeight, MaxIconRows) * IconColumns;
        int identitySlots = ReadAtlasSlots(Identities, IdentityWidth * IdentityColumns, IdentityHeight, MaxIdentityRows)
            * IdentityColumns;

        Require(Catalog.Objects is { Count: <= 2048 } && Catalog.Factions is { Length: >= 1 and <= 4 },
            "A catalog requires 1–4 factions and supports at most 2,048 objects.");

        foreach (var pair in Catalog.Objects!)
        {
            TechTreeObject? item = pair.Value;
            Require(!string.IsNullOrWhiteSpace(pair.Key) && pair.Key.Length <= 64 && item != null &&
                ValidNames(item.Names) && item.Category is "Building" or "Infantry" or "Vehicle" or "Naval" or
                    "Aircraft" or "Protocol" or "License" or "Superweapon" &&
                item.Icon >= -1 && item.Icon < iconSlots &&
                (item.ProtocolEffect == null || ValidText(item.ProtocolEffect, 1000)) &&
                (item.Description == null || ValidText(item.Description, 4096)) &&
                (item.Production == null || item.Production.BuildFrames >= 0),
                "Invalid tech tree object: " + pair.Key);
        }

        foreach (TechTreeFaction faction in Catalog.Factions!)
        {
            Require(faction != null && ValidNames(faction.Names) && faction.Logo >= 0 &&
                faction.Logo < identitySlots && faction.Countries is { Length: <= 3 },
                "Each faction requires a name and logo, and supports up to three subfactions.");

            foreach (TechTreeCountry country in faction!.Countries!)
            {
                Require(country != null && ValidNames(country.Names) && country.Flag >= 0 &&
                    country.Flag < identitySlots && country.Entries is { Length: <= 1024 },
                    "Each subfaction requires a name and flag, and supports up to 1,024 entries.");

                var entries = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                foreach (TechTreeEntry entry in country!.Entries!)
                {
                    Require(entry != null && HasObject(entry.Id) && entries.Add(entry.Id) &&
                        entry.Tier is >= 1 and <= 4 && ValidLinks(entry.Sources) && ValidLinks(entry.Blocks) &&
                        ValidLinks(entry.Stolen) && (entry.GrantedBy == null || ValidLinks(entry.GrantedBy)) &&
                        entry.Needs is { Length: <= 24 } &&
                        entry.Needs.All(group => group is { Length: > 0 } && ValidLinks(group)),
                        "An entry has an invalid ID, tier, or link: " + entry?.Id);
                }
            }
        }
    }

    private bool HasObject(string? id) => id != null && Catalog.Objects.ContainsKey(id);

    private bool ValidLinks(string[]? ids) => ids is { Length: <= 64 } && ids.All(HasObject) &&
        ids.Distinct(StringComparer.Ordinal).Count() == ids.Length;

    private static bool ValidNames(string[]? names) =>
        ValidText(names, 120) && names!.All(name => !string.IsNullOrWhiteSpace(name));

    private static bool ValidText(string[]? values, int maxLength) =>
        values is { Length: 3 } && values.All(value => value != null && value.Length <= maxLength);

    private static int ReadAtlasSlots(byte[] png, int width, int tileHeight, int maxRows)
    {
        // Check the PNG signature and IHDR before passing any image to a decoder.
        byte[] signature = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82];
        Require(png.Length is >= 33 and <= MaxAtlasBytes && signature.SequenceEqual(png.Take(16)),
            "The package artwork must be PNG.");
        int height = ReadInt(20);
        Require(ReadInt(16) == width && height >= tileHeight &&
            height <= tileHeight * maxRows && height % tileHeight == 0,
            "The package artwork has invalid atlas dimensions.");
        return height / tileHeight;

        int ReadInt(int offset) => png[offset] << 24 | png[offset + 1] << 16 | png[offset + 2] << 8 | png[offset + 3];
    }

    private static byte[] ReadEntry(ZipArchive archive, string name, int limit)
    {
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new InvalidDataException("Missing " + name);
        Require(entry.Length > 0 && entry.Length <= limit, "Invalid package entry size: " + name);
        using Stream input = entry.Open();
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            Require(output.Length + count <= entry.Length, "Invalid package entry size: " + name);
            output.Write(buffer, 0, count);
        }
        Require(output.Length == entry.Length, "Incomplete package entry: " + name);
        return output.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] data, CompressionLevel compression)
    {
        using Stream stream = archive.CreateEntry(name, compression).Open();
        stream.Write(data, 0, data.Length);
    }

    private static void Require(bool valid, string message)
    {
        if (!valid)
            throw new InvalidDataException(message);
    }
}
