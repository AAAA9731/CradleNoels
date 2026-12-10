using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CradleNoels.Room.Map;

internal enum RotationMode { Default, Custom, Random, Simulation }
internal enum EnemySpawnMode { StarterOnly, SmartAverage, Independent }

// Each occurrence in the sequence owns its own overrides, including when two rounds share a map.
internal sealed class RoomRoundSlot
{
    private readonly Dictionary<string, EncounterSettings> byBattlefield = new();
    public RoomBattlefield Battlefield { get; private set; }
    internal EncounterSettings Encounter => byBattlefield[Battlefield.ImagePath];

    internal RoomRoundSlot(RoomBattlefield area) => SelectMap(area);

    internal void SelectMap(RoomBattlefield area)
    {
        Battlefield = area;
        if (!byBattlefield.ContainsKey(area.ImagePath))
            byBattlefield.Add(area.ImagePath, new EncounterSettings { UseNative = area.Grade > 0 });
    }
}

internal sealed class EncounterSettings
{
    internal bool UseNative { get; set; }
    internal ObservableCollection<RoomConfigEntry> Enemies { get; } = [];
    internal ObservableCollection<RoomConfigEntry> Weather { get; } = [];
}

internal sealed class BattleRound
{
    internal int Weather { get; }
    internal BattleRound(RoomBattlefield map, IReadOnlyDictionary<string, int> enemies, int weather = -1)
    {
        Map = map;
        Enemies = enemies;
        Weather = weather;
    }

    internal RoomBattlefield Map { get; }
    internal bool IsBoss => Map.IsBoss && Enemies == null;
    // null delegates the entire encounter to the original summoner. An empty override is pure PvP.
    internal IReadOnlyDictionary<string, int> Enemies { get; }
}

internal sealed class RoomRotation
{
    private static readonly IReadOnlyDictionary<string, int> NoEnemies =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>());
    private readonly bool usesEnemies;
    private readonly bool automaticBosses;
    private readonly RotationMode mode;
    private readonly EnemySpawnMode spawnMode;
    private readonly int seed;
    private readonly int variation;
    private readonly BattleRound[] custom;
    private readonly Dictionary<(string, int), RoomBattlefield[]> regions;
    private readonly Dictionary<int, RoomBattlefield[]> tiers;
    private readonly int[] strengths;
    private readonly RoomBattlefield[] bosses;
    private readonly int normalMapCount;
    internal int Count { get; }

    internal RoomRotation(RoomMatchSettings settings, IReadOnlyList<RoomBattlefield> catalog, int seed)
    {
        this.seed = seed;
        usesEnemies = settings.UsesEnemies;
        automaticBosses = usesEnemies && settings.BossRounds;
        mode = settings.Mode;
        spawnMode = settings.SpawnMode;
        variation = settings.Randomness;
        Count = settings.RoundCount;
        if (mode == RotationMode.Simulation) return;
        if (mode == RotationMode.Custom)
        {
            custom = settings.Sequence.Select(slot => new BattleRound(slot.Battlefield, !usesEnemies ? NoEnemies : slot.Battlefield.IsBoss || slot.Encounter.UseNative
                ? null : slot.Encounter.Enemies.ToDictionary(e => e.Key, e => e.Quantity), MapWeather.Mask(slot.Encounter.Weather))).ToArray();
            return;
        }
        bosses = automaticBosses ? catalog.Where(m => m.IsBoss).ToArray() : [];
        if (mode == RotationMode.Default)
        {
            regions = catalog.Where(m => m.Grade > 0 && !m.IsBoss).GroupBy(m => (m.Region, m.Grade))
                .ToDictionary(g => g.Key, g => g.ToArray());
            return;
        }
        tiers = catalog.Where(m => m.Grade >= settings.MinStrength && m.Grade <= settings.MaxStrength &&
                (!usesEnemies || m.EnemyKeys.Count > 0) && !m.IsBoss)
            .GroupBy(m => m.Grade).ToDictionary(g => g.Key, g => g.ToArray());
        strengths = tiers.Keys.OrderBy(g => g).ToArray();
        normalMapCount = tiers.Values.Sum(maps => maps.Length);
    }

    internal BattleRound RoundAt(int index)
    {
        if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (mode == RotationMode.Custom) return custom[index];
        if (mode == RotationMode.Simulation) return new BattleRound(RoomBattlefield.Garage, usesEnemies ? null : NoEnemies);
        if (mode == RotationMode.Default)
        {
            if (automaticBosses && index is 4 or 9)
            {
                string region = index == 4 ? "forest" : "mount";
                return new BattleRound(bosses.Single(m => m.Region == region), null);
            }
            int ordinary = index - (automaticBosses && index > 4 ? 1 : 0) - (automaticBosses && index > 9 ? 1 : 0);
            int stage = ordinary % 8;
            var maps = regions[(stage < 4 ? "forest" : "mount", stage % 4 + 1)];
            var ordinaryRoll = new Random(unchecked(seed + ordinary * 16777619));
            return new BattleRound(maps[ordinaryRoll.Next(maps.Length)], usesEnemies ? null : NoEnemies);
        }
        // The Boss draw is independent of the roll for the ordinary map at this position.
        if (bosses.Length > 0)
        {
            var bossRoll = new Random(unchecked((seed ^ 0x5f356495) + index * 16777619));
            int pick = bossRoll.Next(normalMapCount + bosses.Length);
            if (pick < bosses.Length) return new BattleRound(bosses[pick], null);
        }
        var rng = new Random(unchecked(seed + index * 16777619));
        int tier = RollStrength(rng);
        var choices = tiers[tier];
        var map = choices[rng.Next(choices.Length)];
        if (!usesEnemies) return new BattleRound(map, NoEnemies);
        var pool = map.EnemyKeys.ToArray();
        int types = rng.Next(1, pool.Length + 1);
        var enemies = new Dictionary<string, int>();
        for (int i = 0; i < types; i++)
        {
            int pick = rng.Next(i, pool.Length);
            (pool[i], pool[pick]) = (pool[pick], pool[i]);
            enemies.Add(pool[i], 1);
        }
        return new BattleRound(map, enemies);
    }

    private int RollStrength(Random rng)
    {
        // Blend a central pick with a uniform pick; 100% gives each admissible grade equal odds.
        if (rng.Next(100) < variation) return strengths[rng.Next(strengths.Length)];
        int center = strengths.Length / 2;
        if (strengths.Length % 2 == 0) center -= rng.Next(2);
        return strengths[center];
    }

    // Same per-spawner rounding as the original SmartAverage summoner patch. This applies
    // to each configured enemy count and to the native simultaneous-enemy limit.
    internal int CountForSpawner(int configured, int participants, bool isHost)
    {
        if (participants < 1) throw new ArgumentOutOfRangeException(nameof(participants));
        if (configured < 0) throw new ArgumentOutOfRangeException(nameof(configured));
        if (!usesEnemies) return 0;
        return SpawnCount(spawnMode, configured, participants, isHost);
    }

    internal static int SpawnCount(EnemySpawnMode spawnMode, int configured, int participants, bool isHost)
    {
        return spawnMode switch
        {
            EnemySpawnMode.StarterOnly => isHost ? configured : 0,
            EnemySpawnMode.SmartAverage when participants > 1 =>
                (int)Math.Ceiling(configured * (SmartScale(participants) / participants)),
            _ => configured
        };
    }

    internal static float EncounterScale(EnemySpawnMode mode, int participants) => mode switch
    {
        EnemySpawnMode.SmartAverage => SmartScale(participants),
        EnemySpawnMode.Independent => participants,
        _ => 1f
    };

    private static float SmartScale(int participants) => 1f + 0.25f * (participants - 1);
}
