#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using ClientCore.Extensions;
using ClientCore.I18N;
using Microsoft.Xna.Framework;
using SixLabors.ImageSharp.PixelFormats;

namespace DTAClient.DXGUI.Campaign;

internal sealed record CampaignCountry(byte Id, string Name, string Capital, float Latitude, float Longitude);

/// <summary>Map picking and labels for the historical atlas used by the campaign globe.</summary>
internal sealed class CampaignGeography
{
    public const byte China = 1;
    public const byte MaritimeLine = 254;
    private readonly byte[] atlas;
    private readonly int width;
    private readonly int height;
    private readonly CampaignCountry?[] countries = new CampaignCountry?[256];

    public CampaignGeography()
    {
        using var stream = OpenAsset("countries.png");
        using var mask = SixLabors.ImageSharp.Image.Load<L8>(stream);
        width = mask.Width;
        height = mask.Height;
        atlas = new byte[width * height];
        mask.CopyPixelDataTo(atlas);

        using var rows = new StreamReader(OpenAsset("countries.tsv"));
        using var ids = new StreamReader(OpenAsset("country-ids.txt"));
        string locale = Translation.Instance.LocaleCode;
        int language = locale.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ? 2
            : locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        var entries = new List<CampaignCountry>();
        string? line;
        while ((line = rows.ReadLine()) != null)
        {
            string[] fields = line.Split('\t');
            if (fields.Length != 9 || fields[0] != ids.ReadLine() || entries.Count + 1 >= MaritimeLine)
                throw new InvalidDataException("Campaign country labels do not match the atlas IDs.");

            byte id = (byte)(entries.Count + 1);
            string country = fields[1 + language].L10N("Client:CampaignGlobe:Country:" + fields[0], TranslationNotificationLevel.Verbose);
            string capital = fields[4 + language].L10N("Client:CampaignGlobe:Capital:" + fields[0], TranslationNotificationLevel.Verbose);
            var entry = new CampaignCountry(id, country, capital, float.Parse(fields[7], CultureInfo.InvariantCulture),
                float.Parse(fields[8], CultureInfo.InvariantCulture));
            countries[id] = entry;
            entries.Add(entry);
        }

        if (ids.ReadLine() != null)
            throw new InvalidDataException("The campaign atlas contains a country without labels.");

        Countries = entries;
    }

    public IReadOnlyList<CampaignCountry> Countries { get; }

    public CampaignCountry? GetCountry(byte id) => countries[id];

    public byte GetId(float longitude, float latitude)
    {
        int x = (int)((longitude / MathHelper.TwoPi + 0.5f) * width);
        int y = (int)((0.5f - latitude / MathHelper.Pi) * height);
        return atlas[Math.Min(height - 1, y) * width + (x == width ? 0 : x)];
    }

    public static Stream OpenAsset(string name) => typeof(CampaignGeography).Assembly
        .GetManifestResourceStream("DTAClient.CampaignAssets." + name)
        ?? throw new InvalidOperationException("The campaign map resource is missing: " + name);
}
