#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DTAClient.DXGUI.Generic;

internal sealed record TechTreeCatalog(TechTreeFaction[] Factions, Dictionary<string, TechTreeObject> Objects)
{
    public static TechTreeCatalog Read()
    {
        using var stream = OpenAsset("tree.json");

        return JsonSerializer.Deserialize<TechTreeCatalog>(stream) ??
            throw new InvalidDataException("The War of Dawn tech tree catalog is empty.");
    }

    public static Stream OpenAsset(string name) => typeof(TechTreeCatalog).Assembly
        .GetManifestResourceStream("DTAClient.TechTreeAssets." + name) ??
        throw new InvalidOperationException("The tech tree resource is missing: " + name);
}

internal sealed record TechTreeFaction(string[] Names, int Logo, TechTreeCountry[] Countries);
internal sealed record TechTreeCountry(string[] Names, int Flag, TechTreeEntry[] Entries);
internal sealed record TechTreeObject(string[] Names, string Category, int Icon, string[]? ProtocolEffect = null,
    bool IsDefense = false);
internal sealed record TechTreeEntry(string Id, int Tier, string[] Sources, string[][] Needs, string[] Blocks, string[] Stolen,
    string[]? GrantedBy = null);
