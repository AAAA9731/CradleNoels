using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using CradleLoader;
using UnityEngine;

namespace CradleNoels.Room.Map;

internal sealed class RoomBattlefield
{
    private const string Prefix = "Summon_";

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
    internal string SummonerKey => Label.Substring(Prefix.Length);
    internal IReadOnlyList<string> EnemyKeys { get; }
    public string Layer { get; }
    public string Label { get; }
    public Rect Bounds { get; }
    internal string ImagePath { get; }

    public string Name => Lookup("Summoner_" + Label.Substring(Prefix.Length))
        ?? Lookup("MAP_" + MapKey) ?? MapKey.Replace('_', ' ');

    public string Location
    {
        get
        {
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
