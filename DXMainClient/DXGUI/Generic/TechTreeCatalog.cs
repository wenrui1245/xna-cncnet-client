#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DTAClient.DXGUI.Generic;

internal sealed record TechTreeCatalog(TechTreeFaction[] Factions, Dictionary<string, TechTreeObject> Objects)
{
    public static TechTreeCatalog Read()
    {
        using var stream = OpenAsset("tree.json");

        var catalog = JsonSerializer.Deserialize<TechTreeCatalog>(stream) ??
            throw new InvalidDataException("The War of Dawn tech tree catalog is empty.");
        catalog.Normalize();
        return catalog;
    }

    public void Normalize(TechTreeCatalog? builtIn = null)
    {
        if (builtIn != null)
        {
            foreach (string id in Objects.Keys.ToArray())
            {
                TechTreeObject item = Objects[id];
                if (!builtIn.Objects.TryGetValue(id, out var original))
                    continue;
                if (item.Description == null || item.Production == null)
                {
                    Objects[id] = item with
                    {
                        Description = item.Description ?? (string[]?)original.Description?.Clone(),
                        Production = item.Production ?? original.Production
                    };
                }
            }
        }

        foreach (TechTreeEntry[] entries in Factions.SelectMany(faction => faction.Countries).Select(country => country.Entries))
        {
            for (int i = 0; i < entries.Length; i++)
            {
                TechTreeEntry entry = entries[i];
                string[][] unique = TechTreeEntry.DistinctRequirements(entry.Needs);
                if (unique.Length != entry.Needs.Length)
                    entries[i] = entry with { Needs = unique };
            }
        }
    }

    public static Stream OpenAsset(string name) => typeof(TechTreeCatalog).Assembly
        .GetManifestResourceStream("DTAClient.TechTreeAssets." + name) ??
        throw new InvalidOperationException("The tech tree resource is missing: " + name);
}

internal sealed record TechTreeFaction(string[] Names, int Logo, TechTreeCountry[] Countries);
internal sealed record TechTreeCountry(string[] Names, int Flag, TechTreeEntry[] Entries);
internal sealed record TechTreeObject(string[] Names, string Category, int Icon, string[]? ProtocolEffect = null,
    bool IsDefense = false, string[]? Description = null, TechTreeProduction? Production = null);
internal sealed record TechTreeProduction(int Cost, int Power, int BuildFrames);
internal sealed record TechTreeEntry(string Id, int Tier, string[] Sources, string[][] Needs, string[] Blocks, string[] Stolen,
    string[]? GrantedBy = null)
{
    public static string[][] DistinctRequirements(IEnumerable<string[]> requirements)
    {
        var groups = new List<string[]>();
        foreach (string[] group in requirements)
        {
            if (!groups.Any(existing => existing.Length == group.Length &&
                !existing.Except(group, StringComparer.Ordinal).Any()))
                groups.Add(group);
        }
        return groups.ToArray();
    }
}
