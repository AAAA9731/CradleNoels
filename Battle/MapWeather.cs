using System;
using System.Collections.Generic;
using System.IO;
using nel;

namespace CradleNoels.Battle;

internal static class MapWeather
{
    internal static bool Conflict(WeatherItem.WEATHER a, WeatherItem.WEATHER b) =>
        (WeatherItem.getDescription(a).conflict & (1u << (int)b)) != 0 ||
        (WeatherItem.getDescription(b).conflict & (1u << (int)a)) != 0;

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

    private const string Flag = "CradleNoelsMatchWeather";
    private static NightController active;
    internal static bool Overrides(NightController night) => active != null && active == night;
    internal static void Apply(NightController night, int mask)
    {
        if (mask < 0 || night == null || active == night) return;
        Clear();
        active = night;
        night.initTemporaryWeather(Flag, 0);
        night.applyWeatherDebug("NORMAL");
        night.initTemporaryWeather(Flag, mask);
    }

    internal static void Clear()
    {
        active?.initTemporaryWeather(Flag, -1);
        active = null;
    }
}
