using System;
using System.Collections.ObjectModel;
using CradleLoader;
using CradleLoader.UI;
using CradleNoels.Localization;

namespace CradleNoels.Room
{
    internal enum GameMode { PvP, PvE, PvPvE }
    internal enum FactionAssignment { PlayerChoice, Random, FreeForAll }

    internal sealed class RoomMatchSettings : CuiViewModel
    {
        internal int NextMatchSeed { get; set; } = Guid.NewGuid().GetHashCode();

        internal RoomRotation PreviewRotation(System.Collections.Generic.IReadOnlyList<RoomBattlefield> areas) =>
            new RoomRotation(this, areas, NextMatchSeed);

        internal RoomRotation CreateRotation(System.Collections.Generic.IReadOnlyList<RoomBattlefield> areas)
        {
            var match = PreviewRotation(areas);
            NextMatchSeed = Guid.NewGuid().GetHashCode();
            return match;
        }

        private GameMode mainMode = GameMode.PvP;
        private FactionAssignment assignment;
        private int factionCount = 2;

        internal GameMode MainMode
        {
            get => mainMode;
            set
            {
                if (!Set(ref mainMode, value)) return;
                OnPropertyChanged(nameof(MainModeLabel));
                OnPropertyChanged(nameof(HasPlayerCombat));
                OnPropertyChanged(nameof(UsesFactions));
                OnPropertyChanged(nameof(UsesEnemies));
                OnPropertyChanged(nameof(RoundCount));
            }
        }

        public string MainModeLabel => MainMode.ToString();
        public bool HasPlayerCombat => MainMode != GameMode.PvE;
        internal bool FreeForAll => HasPlayerCombat && Assignment == FactionAssignment.FreeForAll;
        public bool UsesFactions => HasPlayerCombat && !FreeForAll;
        public bool UsesEnemies => MainMode != GameMode.PvP;
        internal bool AreOpponents(int firstFaction, int secondFaction) =>
            HasPlayerCombat && firstFaction > 0 && secondFaction > 0 && firstFaction != secondFaction;

        internal FactionAssignment Assignment
        {
            get => assignment;
            set
            {
                if (!Set(ref assignment, value)) return;
                OnPropertyChanged(nameof(AssignmentLabel));
                OnPropertyChanged(nameof(UsesFactions));
            }
        }

        public string AssignmentLabel => Assignment switch
        {
            FactionAssignment.Random => CradleNoelsText.cradlenoels_faction_random,
            FactionAssignment.FreeForAll => CradleNoelsText.cradlenoels_ffa,
            _ => CradleNoelsText.cradlenoels_faction_choice
        };

        public int FactionCount
        {
            get => factionCount;
            set => Set(ref factionCount, Math.Max(2, value));
        }

        private int rounds = 8;
        private bool bossRounds = true;
        private RotationMode mode;
        private bool onlyLocalEnemyTargets = true;
        public bool OnlyLocalEnemyTargets
        {
            get => onlyLocalEnemyTargets;
            set { if (Set(ref onlyLocalEnemyTargets, value)) OnPropertyChanged(nameof(LocalTargetsDisplay)); }
        }

        public string LocalTargetsDisplay => (onlyLocalEnemyTargets ? "☑ " : "☐ ") + CradleNoelsText.cradlenoels_localtargets;

        private EnemySpawnMode spawnMode;
        private int minStrength = 1;
        private int maxStrength = 4;
        private int randomness = 100;

        internal RoomMatchSettings()
        {
            Sequence.CollectionChanged += (_, _) => OnPropertyChanged(nameof(RoundCount));
            Loadout.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ItemsLabel));
            DisabledPlugins.CollectionChanged += (_, _) => OnPropertyChanged(nameof(PluginsLabel));
            DisabledSkills.CollectionChanged += (_, _) => OnPropertyChanged(nameof(SkillsLabel));
            DisabledMagic.CollectionChanged += (_, _) => OnPropertyChanged(nameof(MagicLabel));
        }
        private int initialDanger;
        private bool unlockDangerCap;
        private int dangerPerRound;
        private bool simUnlimitedTime;
        private int startHp = 100;
        private int startMp = 100;
        private int startCrack;

        // The vanilla meter uses 16 points per day and caps at 10 days.
        private const int VanillaDangerCap = (int)nel.NightController.DANGER_MAX * nel.NightController.LEVEL_ONE_DAY;
        internal int DangerCap => UnlockDangerCap ? int.MaxValue : VanillaDangerCap;

        internal int DangerAfterBattle(int currentDanger, int gainedDanger) =>
            LimitDanger((long)currentDanger + gainedDanger);

        /// <summary>Danger at the start of a round; round is the 0-based round index.</summary>
        internal int DangerAt(int round) => LimitDanger((long)InitialDanger + (long)round * DangerPerRound);

        private int LimitDanger(long value) => (int)Math.Clamp(value, 0L, DangerCap);

        public int InitialDanger
        {
            get => initialDanger;
            set => Set(ref initialDanger, LimitDanger(value));
        }

        public bool UnlockDangerCap
        {
            get => unlockDangerCap;
            set
            {
                if (!Set(ref unlockDangerCap, value)) return;
                if (initialDanger > DangerCap) InitialDanger = DangerCap;
                if (dangerPerRound > DangerCap) DangerPerRound = DangerCap;
                OnPropertyChanged(nameof(CapDisplay));
            }
        }

        public string CapDisplay => (UnlockDangerCap ? "√  " : "–  ") + CradleNoelsText.cradlenoels_room_unlock_danger_cap;

        public int DangerPerRound
        {
            get => dangerPerRound;
            set => Set(ref dangerPerRound, LimitDanger(value));
        }

        // Initial state every player starts a round with. One set of values for everyone.
        /// <summary>Starting HP, percent of max HP.</summary>
        public int StartHp
        {
            get => startHp;
            set => Set(ref startHp, Math.Clamp(value, 1, 100));
        }

        /// <summary>Starting MP, percent of max MP.</summary>
        public int StartMp
        {
            get => startMp;
            set => Set(ref startMp, Math.Clamp(value, 0, 100));
        }

        /// <summary>Number of cracks in the mana gauge at the start of a round.</summary>
        public int StartCrack
        {
            get => startCrack;
            set => Set(ref startCrack, Math.Clamp(value, 0, 21));
        }

        // Simulation only: the battle has no time limit.
        public bool SimUnlimitedTime
        {
            get => simUnlimitedTime;
            set { if (Set(ref simUnlimitedTime, value)) OnPropertyChanged(nameof(SimUnlimitedDisplay)); }
        }

        public string SimUnlimitedDisplay => (SimUnlimitedTime ? "√  " : "–  ") + CradleNoelsText.cradlenoels_sim_unlimited;

        public int Rounds
        {
            get => rounds;
            set
            {
                if (Set(ref rounds, Math.Max(1, value))) OnPropertyChanged(nameof(RoundCount));
            }
        }

        public bool BossRounds
        {
            get => bossRounds;
            set { if (Set(ref bossRounds, value)) OnPropertyChanged(nameof(RoundCount)); }
        }

        internal ObservableCollection<RoomRoundSlot> Sequence { get; } = [];
        public int RoundCount => Mode switch
        {
            RotationMode.Custom => Sequence.Count,
            RotationMode.Simulation => 1,
            RotationMode.Default when UsesEnemies && BossRounds => Rounds + (Rounds >= 4 ? 1 : 0) + (Rounds >= 8 ? 1 : 0),
            _ => Rounds
        };

        // The route order the room had before a simulation match, which is a mode only while it runs.
        private RotationMode routeMode;
        internal RotationMode RouteMode => IsSimulation ? routeMode : Mode;

        internal RotationMode Mode
        {
            get => mode;
            set
            {
                if (value == RotationMode.Simulation && mode != value) routeMode = mode;
                if (!Set(ref mode, value)) return;
                OnPropertyChanged(nameof(ModeLabel));
                OnPropertyChanged(nameof(RoundCount));
                OnPropertyChanged(nameof(UsesRoundInput));
                OnPropertyChanged(nameof(IsCustom));
                OnPropertyChanged(nameof(IsSimulation));
            }
        }

        public bool IsCustom => Mode == RotationMode.Custom;
        public bool IsSimulation => Mode == RotationMode.Simulation;
        public bool UsesRoundInput => !IsCustom && !IsSimulation;
        public string ModeLabel => Mode switch
        {
            RotationMode.Custom => CradleNoelsText.cradlenoels_route_custom,
            RotationMode.Random => CradleNoelsText.cradlenoels_route_random,
            RotationMode.Simulation => CradleNoelsText.cradlenoels_sim_name,
            _ => CradleNoelsText.cradlenoels_route_default
        };

        internal EnemySpawnMode SpawnMode
        {
            get => spawnMode;
            set { if (Set(ref spawnMode, value)) OnPropertyChanged(nameof(SpawnLabel)); }
        }

        public string SpawnLabel => SpawnMode switch
        {
            EnemySpawnMode.SmartAverage => CradleNoelsText.cradlenoels_multiplayer_enemy_smart,
            EnemySpawnMode.Independent => CradleNoelsText.cradlenoels_multiplayer_enemy_independent,
            _ => CradleNoelsText.cradlenoels_multiplayer_enemy_starter
        };

        // Normal 0.30i battlefields cover grades 1–4. Grade 5 is reserved for boss/event fights.
        public int MinStrength
        {
            get => minStrength;
            set
            {
                if (Set(ref minStrength, Math.Clamp(value, 1, 4)) && maxStrength < minStrength)
                    MaxStrength = minStrength;
            }
        }
        public int MaxStrength
        {
            get => maxStrength;
            set
            {
                if (Set(ref maxStrength, Math.Clamp(value, 1, 4)) && minStrength > maxStrength)
                    MinStrength = maxStrength;
            }
        }
        public int Randomness
        {
            get => randomness;
            set => Set(ref randomness, Math.Clamp(value, 0, 100));
        }

        /// <summary>Items every player starts with (Quantity is the count).</summary>
        public ObservableCollection<RoomConfigEntry> Loadout { get; } = [];
        /// <summary>Plugins, skills and magic that are switched off in this room; everything else stays allowed. Quantity is unused.</summary>
        public ObservableCollection<RoomConfigEntry> DisabledPlugins { get; } = [];
        public ObservableCollection<RoomConfigEntry> DisabledSkills { get; } = [];
        public ObservableCollection<RoomConfigEntry> DisabledMagic { get; } = [];

        internal ObservableCollection<RoomConfigEntry> ListFor(RoomCategory category) => category switch
        {
            RoomCategory.Items => Loadout,
            RoomCategory.Plugins => DisabledPlugins,
            RoomCategory.Skills => DisabledSkills,
            RoomCategory.Magic => DisabledMagic,
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };

        public string ItemsLabel => $"{RoomCategory.Items.Title()} ({Loadout.Count})";
        public string PluginsLabel => $"{RoomCategory.Plugins.Title()} (-{DisabledPlugins.Count})";
        public string SkillsLabel => $"{RoomCategory.Skills.Title()} (-{DisabledSkills.Count})";
        public string MagicLabel => $"{RoomCategory.Magic.Title()} (-{DisabledMagic.Count})";
    }

    internal enum RoomEntryKind
    {
        Equipment,
        Item,
        Enemy,
        // Appended: the wire format carries the numeric value, so the earlier ones must not move.
        Plugin,
        Skill,
        Magic,
        Weather
    }

    /// <summary>The content lists a room can edit. Items carry a count; plugins, skills and magic are disabled lists.</summary>
    internal enum RoomCategory { Items, Enemies, Plugins, Skills, Magic, Weather }

    internal static class RoomCategories
    {
        internal static RoomCategory Of(RoomEntryKind kind) => kind switch
        {
            RoomEntryKind.Enemy => RoomCategory.Enemies,
            RoomEntryKind.Weather => RoomCategory.Weather,
            RoomEntryKind.Plugin => RoomCategory.Plugins,
            RoomEntryKind.Skill => RoomCategory.Skills,
            RoomEntryKind.Magic => RoomCategory.Magic,
            _ => RoomCategory.Items
        };

        /// <summary>Plugins, skills and magic are on/off lists without quantities.</summary>
        internal static bool IsToggle(this RoomCategory category) =>
            category is RoomCategory.Plugins or RoomCategory.Skills or RoomCategory.Magic;

        /// <summary>The vanilla menu tab title, so the names match the game.</summary>
        internal static string Title(this RoomCategory category) => category switch
        {
            RoomCategory.Enemies => CradleNoelsText.cradlenoels_room_enemies,
            RoomCategory.Weather => CradleNoelsText.cradlenoels_weather,
            RoomCategory.Plugins => CLAPI.Localization.Text("&&GameMenu_Category_Title_enhancer"),
            RoomCategory.Skills => CLAPI.Localization.Text("&&GameMenu_Category_Title_skill"),
            RoomCategory.Magic => CLAPI.Localization.Text("&&GameMenu_Category_Title_magic"),
            _ => CLAPI.Localization.Text("&&GameMenu_Category_Title_item")
        };
    }

    internal sealed class RoomConfigEntry : CuiViewModel
    {
        private int quantity = 1;

        internal RoomConfigEntry(RoomCatalogEntry content)
        {
            Content = content;
        }

        internal RoomCatalogEntry Content { get; }
        internal RoomEntryKind Kind => Content.Kind;
        public string Name => Content.Name;
        public string Key => Content.Key;

        public string KindLabel => Kind switch
        {
            RoomEntryKind.Equipment => CradleNoelsText.cradlenoels_room_equipment,
            RoomEntryKind.Item => CradleNoelsText.cradlenoels_room_item,
            RoomEntryKind.Enemy => CradleNoelsText.cradlenoels_room_enemy,
            _ => RoomCategories.Of(Kind).Title(),
        };


        public int Quantity
        {
            get => quantity;
            set => Set(ref quantity, Math.Max(1, value));
        }
    }
}
