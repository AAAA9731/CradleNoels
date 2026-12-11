using System;
using System.Collections.Generic;
using System.IO;
using CradleLoader;
using CradleLoader.API;
using nel;

namespace CradleNoels.Battle;

internal static class MapWeather
{
    internal static bool Conflict(WeatherItem.WEATHER a, WeatherItem.WEATHER b) =>
        CLAPI.Game.World.WeatherConflicts((GameWeather)a, (GameWeather)b);

    internal static int Mask(IEnumerable<RoomConfigEntry> entries)
    {
        int mask = 0;
        foreach (var e in entries)
        {
            if (!Enum.TryParse(e.Key, out WeatherItem.WEATHER w) || w <= WeatherItem.WEATHER.NORMAL || w >= WeatherItem.WEATHER._MAX || w.ToString() != e.Key)
                throw new InvalidDataException("Unknown weather: " + e.Key);
            mask |= 1 << (int)w;
        }
        return mask;
    }

    internal static void RestoreList(int mask, EncounterSettings encounter, RoomWireCatalog catalog)
    {
        if ((mask & ~((1 << (int)WeatherItem.WEATHER._MAX) - 2)) != 0) throw new InvalidDataException("Unknown weather flags.");
        for (int i = 1; i < (int)WeatherItem.WEATHER._MAX; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            string key = ((WeatherItem.WEATHER)i).ToString();
            encounter.Weather.Add(new RoomConfigEntry(catalog.Entry(RoomEntryKind.Weather, key, key)));
        }
    }

    private static IDisposable active;
    private static int appliedMask = -1;

    internal static void Apply(int mask)
    {
        if (mask < 0 || mask == appliedMask) return;
        var kinds = new List<GameWeather>();
        for (int i = 1; i < (int)WeatherItem.WEATHER._MAX; i++)
            if ((mask & (1 << i)) != 0) kinds.Add((GameWeather)i);
        var next = CLAPI.Game.World.OverrideWeather(kinds.ToArray());
        if (next == null) return;
        active?.Dispose();
        active = next;
        appliedMask = mask;
    }

    internal static void Clear()
    {
        var previous = active;
        active = null;
        appliedMask = -1;
        previous?.Dispose();
    }
}
