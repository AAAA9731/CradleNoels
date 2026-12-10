using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CradleNoels.Room;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace CradleNoels.Network;

[JsonObject(ItemRequired = Required.Always)]
internal sealed class MatchConfiguration
{
    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        Converters = { new StringEnumConverter { AllowIntegerValues = false } },
        TypeNameHandling = TypeNameHandling.None,
        CheckAdditionalContent = true
    };

    public int Version { get; set; }
    public int Seed { get; set; }
    public GameMode MainMode { get; set; }
    public FactionAssignment Assignment { get; set; }
    public int FactionCount { get; set; }
    public RotationMode RoundOrder { get; set; }
    public EnemySpawnMode SpawnMode { get; set; }
    public bool OnlyLocalEnemyTargets { get; set; } = true;
    public int Rounds { get; set; }
    [JsonProperty(Required = Required.Default)] public bool BossRounds { get; set; } = true;
    public bool UnlockDangerCap { get; set; }
    public int InitialDanger { get; set; }
    // Added after the first presets were saved: a missing value means no growth and no time limit change.
    [JsonProperty(Required = Required.Default)] public int DangerPerRound { get; set; }
    [JsonProperty(Required = Required.Default)] public bool SimUnlimitedTime { get; set; }
    // Added later: a missing value keeps the default start state (full HP and MP, no cracks).
    [JsonProperty(Required = Required.Default)] public int StartHp { get; set; } = 100;
    [JsonProperty(Required = Required.Default)] public int StartMp { get; set; } = 100;
    [JsonProperty(Required = Required.Default)] public int StartCrack { get; set; }
    public int MinStrength { get; set; }
    public int MaxStrength { get; set; }
    public int Randomness { get; set; }
    public Entry[] Loadout { get; set; }
    // Added after the first presets were saved: a missing list means nothing is disabled.
    [JsonProperty(Required = Required.Default)] public Entry[] DisabledPlugins { get; set; } = [];
    [JsonProperty(Required = Required.Default)] public Entry[] DisabledSkills { get; set; } = [];
    [JsonProperty(Required = Required.Default)] public Entry[] DisabledMagic { get; set; } = [];
    public Round[] Sequence { get; set; }

    [JsonObject(ItemRequired = Required.Always)]
    internal sealed class Entry
    {
        public RoomEntryKind Kind { get; set; }
        public string Key { get; set; }
        public string Name { get; set; }
        public int Quantity { get; set; }

        internal static Entry From(RoomConfigEntry entry) => new()
        {
            Kind = entry.Kind, Key = entry.Key, Name = entry.Name, Quantity = entry.Quantity
        };
    }

    [JsonObject(ItemRequired = Required.Always)]
    internal sealed class Round
    {
        public string Battlefield { get; set; }
        public bool UseNative { get; set; }
        public Entry[] Enemies { get; set; }
        public int Weather { get; set; }
    }

    // A saved preset keeps the route order, never the running simulation.
    internal static byte[] Encode(RoomMatchSettings s, bool preset = false)
    {
        var config = new MatchConfiguration
        {
            Version = 1, Seed = s.NextMatchSeed, MainMode = s.MainMode, Assignment = s.Assignment,
            FactionCount = s.FactionCount, RoundOrder = preset ? s.RouteMode : s.Mode, SpawnMode = s.SpawnMode, Rounds = s.Rounds, OnlyLocalEnemyTargets = s.OnlyLocalEnemyTargets,
            InitialDanger = s.InitialDanger, UnlockDangerCap = s.UnlockDangerCap, BossRounds = s.BossRounds,
            DangerPerRound = s.DangerPerRound, SimUnlimitedTime = s.SimUnlimitedTime,
            StartHp = s.StartHp, StartMp = s.StartMp, StartCrack = s.StartCrack,
            MinStrength = s.MinStrength, MaxStrength = s.MaxStrength, Randomness = s.Randomness,
            Loadout = s.Loadout.Select(Entry.From).ToArray(),
            DisabledPlugins = s.DisabledPlugins.Select(Entry.From).ToArray(),
            DisabledSkills = s.DisabledSkills.Select(Entry.From).ToArray(),
            DisabledMagic = s.DisabledMagic.Select(Entry.From).ToArray(),
            Sequence = s.Sequence.Select(slot => new Round
            {
                Battlefield = slot.Battlefield.ImagePath, UseNative = slot.Encounter.UseNative,
                Enemies = slot.Encounter.Enemies.Select(Entry.From).ToArray(), Weather = MapWeather.Mask(slot.Encounter.Weather)
            }).ToArray()
        };
        return Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(config, Formatting.Indented, JsonSettings));
    }

    internal static MatchConfiguration Decode(byte[] bytes) =>
        JsonConvert.DeserializeObject<MatchConfiguration>(Encoding.UTF8.GetString(bytes), JsonSettings)
        ?? throw new InvalidDataException("Missing room configuration.");

    internal static void Save(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path)) { File.Replace(temporary, path, null); }
        }
        finally { File.Delete(temporary); }
    }

    internal void Apply(RoomMatchSettings target, RoomWireCatalog catalog, bool restorePreset = false)
    {
        if (Version != 1 || !Enum.IsDefined(typeof(GameMode), MainMode) || !Enum.IsDefined(typeof(FactionAssignment), Assignment)
            || !Enum.IsDefined(typeof(RotationMode), RoundOrder) || !Enum.IsDefined(typeof(EnemySpawnMode), SpawnMode)
            || FactionCount < 2 || Rounds < 1 || InitialDanger < 0 || DangerPerRound < 0 || MinStrength < 1 || MaxStrength > 4
            || StartHp is < 1 or > 100 || StartMp is < 0 or > 100 || StartCrack is < 0 or > 21
            || MinStrength > MaxStrength || Randomness is < 0 or > 100 || Sequence == null)
            throw new InvalidDataException("Invalid match settings.");

        // Resolve the entire snapshot before replacing lists bound to the lobby.
        var loadout = Resolve(Loadout, catalog, RoomCategory.Items);
        var plugins = Resolve(DisabledPlugins ?? [], catalog, RoomCategory.Plugins);
        var skills = Resolve(DisabledSkills ?? [], catalog, RoomCategory.Skills);
        var magic = Resolve(DisabledMagic ?? [], catalog, RoomCategory.Magic);
        var slots = new List<RoomRoundSlot>(Sequence.Length);
        foreach (var round in Sequence)
        {
            if (string.IsNullOrEmpty(round?.Battlefield)) throw new InvalidDataException("Missing battlefield.");
            var slot = new RoomRoundSlot(catalog.Map(round.Battlefield));
            slot.Encounter.UseNative = round.UseNative;
            MapWeather.RestoreList(round.Weather, slot.Encounter, catalog);
            foreach (var entry in Resolve(round.Enemies, catalog, RoomCategory.Enemies)) slot.Encounter.Enemies.Add(entry);
            slots.Add(slot);
        }

        if (!restorePreset) target.NextMatchSeed = Seed;
        target.MainMode = MainMode;
        target.Assignment = Assignment;
        target.FactionCount = FactionCount;
        target.Mode = restorePreset && RoundOrder == RotationMode.Simulation ? RotationMode.Default : RoundOrder;
        target.SpawnMode = SpawnMode;
        target.OnlyLocalEnemyTargets = OnlyLocalEnemyTargets;
        target.Rounds = Rounds;
        target.BossRounds = BossRounds;
        target.UnlockDangerCap = UnlockDangerCap;
        target.InitialDanger = InitialDanger;
        target.DangerPerRound = DangerPerRound;
        target.SimUnlimitedTime = SimUnlimitedTime;
        target.StartHp = StartHp;
        target.StartMp = StartMp;
        target.StartCrack = StartCrack;
        target.MinStrength = MinStrength;
        target.MaxStrength = MaxStrength;
        target.Randomness = Randomness;
        target.Loadout.Clear();
        foreach (var entry in loadout) target.Loadout.Add(entry);
        Replace(target.DisabledPlugins, plugins);
        Replace(target.DisabledSkills, skills);
        Replace(target.DisabledMagic, magic);
        target.Sequence.Clear();
        foreach (var slot in slots) target.Sequence.Add(slot);
    }

    private static void Replace(System.Collections.ObjectModel.ObservableCollection<RoomConfigEntry> target, List<RoomConfigEntry> entries)
    {
        target.Clear();
        foreach (var entry in entries) target.Add(entry);
    }

    private static List<RoomConfigEntry> Resolve(Entry[] entries, RoomWireCatalog catalog, RoomCategory category)
    {
        if (entries == null) throw new InvalidDataException("Missing entry list.");
        var result = new List<RoomConfigEntry>(entries.Length);
        var keys = new HashSet<(RoomEntryKind, string)>();
        foreach (var e in entries)
        {
            if (e == null || !Enum.IsDefined(typeof(RoomEntryKind), e.Kind) || RoomCategories.Of(e.Kind) != category
                || string.IsNullOrEmpty(e.Key) || !keys.Add((e.Kind, e.Key)) || e.Quantity < 1)
                throw new InvalidDataException("Invalid room entry.");
            result.Add(new RoomConfigEntry(catalog.Entry(e.Kind, e.Key, e.Name)) { Quantity = e.Quantity });
        }
        return result;
    }
}
