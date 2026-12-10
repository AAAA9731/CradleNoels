using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using CradleLoader;
using CradleNoels.Localization;
using UnityEngine;

namespace CradleNoels.Room.Map;

internal sealed class RoomBattlefield
{
    private const string Prefix = "Summon_";

    private RoomBattlefield(string mapKey, string label, bool simulation)
    {
        MapKey = mapKey;
        Label = label;
        Simulation = simulation;
        Layer = "";
        ImagePath = "";
        EnemyKeys = Array.Empty<string>();
    }

    // The battle simulator uses the garage map. It is not part of the catalog.
    internal static RoomBattlefield Garage { get; } = new("school_in_garage", "SmnC_garage", simulation: true);

    internal RoomBattlefield(XElement area, XElement encounter)
    {
        MapKey = (string)area.Attribute("map");
        Layer = (string)area.Attribute("layer");
        Label = (string)area.Attribute("label");
        Bounds = new Rect((float)area.Attribute("x"), (float)area.Attribute("y"),
            (float)area.Attribute("w"), (float)area.Attribute("h"));
        ImagePath = "battlefields/" + (string)area.Attribute("image");
        Grade = (int?)encounter?.Attribute("grade") ?? 0;
        EnemyKeys = ((string)encounter?.Attribute("enemies") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
    }

    public string MapKey { get; }
    public string Region => MapKey.Split('_')[0];
    public int Grade { get; }
    internal string SummonerKey => Simulation ? Label : Label.Substring(Prefix.Length);
    internal string BossKey => SummonerKey switch
    {
        "forest_nusi_coroseum" => "BOSS_NUSI_0",
        "mount_spider_coroseum" => "BOSS_SPIDER_0",
        _ => null
    };
    internal bool IsBoss => Label != null && BossKey != null;
    internal IReadOnlyList<string> EnemyKeys { get; }
    public string Layer { get; }
    public string Label { get; }
    public Rect Bounds { get; }
    internal string ImagePath { get; }
    internal bool Simulation { get; }

    public string Name => Simulation ? CradleNoelsText.cradlenoels_sim_name
        : Lookup("Summoner_" + SummonerKey) ?? Lookup("MAP_" + MapKey) ?? MapKey.Replace('_', ' ');

    public string Location
    {
        get
        {
            if (Simulation) return "";
            string region = MapKey.Split('_')[0];
            var names = new[] { Lookup("Area_" + region), Lookup("MAP_" + MapKey) };
            return string.Join(" · ", names.Where(s => !string.IsNullOrEmpty(s) && s != Name).Distinct());
        }
    }

    private static string Lookup(string key)
    {
        string text = CLAPI.Localization.Get(key);
        return string.IsNullOrWhiteSpace(text) ? null : text.Replace("\\b", " ").Replace("\\n", " ").Trim();
    }

    internal static IReadOnlyList<RoomBattlefield> Load()
    {
        var resources = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
        XDocument Read(string file)
        {
            using var bytes = resources.Bytes("battlefields/" + file);
            using var stream = new MemoryStream(bytes.Value, writable: false);
            return XDocument.Load(stream);
        }
        return ReadCatalog(Read("catalog.xml"), Read("encounters.xml"));
    }

    internal static IReadOnlyList<RoomBattlefield> ReadCatalog(XDocument areas, XDocument encounters)
    {
        var scripts = encounters.Root.Elements("summoner").ToDictionary(e => (string)e.Attribute("key"));
        return areas.Root.Elements("area").Select(area =>
        {
            scripts.TryGetValue(((string)area.Attribute("label")).Substring(Prefix.Length), out var script);
            return new RoomBattlefield(area, script);
        }).ToArray();
    }
}
