using System;
using System.Collections.Generic;

using ClientCore.Extensions;

namespace DTAClient.DXGUI.Campaign;

/// <summary>Geographic locations from War of Dawn's Battle.ini mission briefings.</summary>
internal static class WoDCampaignLocations
{
    public static bool IsYuriRevengeMission(string codeName) =>
        codeName.Length == 5 && codeName[4] is >= '1' and <= '7' &&
        (codeName.StartsWith("ALL0", StringComparison.OrdinalIgnoreCase) ||
         codeName.StartsWith("SOV0", StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyDictionary<string, CampaignSite> Read()
    {
        var sites = new Dictionary<string, CampaignSite>(StringComparer.OrdinalIgnoreCase);

        Add("NewYork", "New York", 40.71f, -74.01f, "OALL01", "OSOV03");
        Add("Colorado", "Air Force Academy, Colorado", 39.02f, -104.89f, "OALL02");
        Add("Washington", "Washington, DC", 38.89f, -77.04f, "OALL03", "OALL06", "SOV1", "OSOV08");
        Add("Chicago", "Chicago", 41.88f, -87.63f, "OALL04");
        Add("Oder", "German–Polish border (area)", 52.34f, 14.55f, "OALL05");
        Add("PearlHarbor", "Pearl Harbor", 21.35f, -157.97f, "OALL07", "OSOV06");
        Add("StLouis", "St. Louis", 38.63f, -90.20f, "OALL08");
        Add("Tulum", "Tulum", 20.21f, -87.43f, "OALL09");
        Add("BlackForest", "Black Forest (area)", 47.88f, 8.01f, "OALL10", "SOV02");
        Add("FloridaKeys", "Florida Keys (area)", 24.73f, -81.03f, "OALL11");
        Add("Moscow", "Moscow", 55.75f, 37.62f, "OALL12", "OSOV11");
        Add("FloridaCoast", "Florida coast (area)", 28.40f, -80.60f, "OSOV02");
        Add("Vladivostok", "Vladivostok", 43.12f, 131.89f, "OSOV04");
        Add("Paris", "Paris", 48.86f, 2.35f, "OSOV05");
        Add("Urals", "Ural Mountains (area)", 59.00f, 59.50f, "OSOV07");
        Add("SanAntonio", "San Antonio", 29.43f, -98.49f, "OSOV09");
        Add("VirginIslands", "US Virgin Islands (area)", 18.34f, -64.93f, "OSOV10");
        Add("PointHope", "Point Hope, Alaska", 68.35f, -166.81f, "OSOV12");
        Add("SanFrancisco", "San Francisco", 37.77f, -122.42f, "ALL01", "SOV01", "WDALL01", "YURI01");
        Add("LosAngeles", "Los Angeles", 34.05f, -118.24f, "ALL02");
        Add("Seattle", "Seattle", 47.61f, -122.33f, "ALL03");
        Add("Egypt", "Egypt (area)", 26.80f, 30.80f, "ALL04");
        Add("Sydney", "Sydney", -33.87f, 151.21f, "ALL05");
        Add("London", "London", 51.51f, -0.13f, "ALL06", "SOV03");
        Add("Antarctica", "Antarctica (area)", -80f, 0f, "ALL07");
        Add("Morocco", "Morocco (area)", 31.79f, -7.09f, "SOV04");
        Add("PacificIsland", "Pacific Ocean (approximate area)", -10f, -160f, "SOV05");
        sites.Add("SOV06", new CampaignSite("Moon".L10N("Client:CampaignGlobe:Location:Moon"), 0f, 0f, OnMoon: true));
        Add("Transylvania", "Transylvania (area)", 46.55f, 24.56f, "SOV07");
        Add("Panama", "Panama Canal (area)", 9.10f, -79.70f, "WDALL02");
        Add("Warsaw", "Warsaw, Vistula River", 52.24f, 21.03f, "WDSOV01");
        Add("Kyiv", "Kyiv, Dnieper River", 50.45f, 30.54f, "WDSOV02");
        Add("SinoSovietBorder", "Sino-Soviet border (area)", 49.62f, 117.46f, "WDCN01");

        return sites;

        void Add(string key, string name, float latitude, float longitude, params string[] missions)
        {
            var site = new CampaignSite(name.L10N("Client:CampaignGlobe:Location:" + key), latitude, longitude);
            foreach (string mission in missions)
                sites.Add(mission, site);
        }
    }
}
