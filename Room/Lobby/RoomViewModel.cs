using System;
using System.Collections.ObjectModel;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Host;
using CradleNoels.Localization;
using CradleNoels.Title;

namespace CradleNoels.Room.Lobby;

internal sealed class RoomViewModel : CuiViewModel
{
    private readonly Random backgroundRandom = new();
    private bool started;
    private bool? pendingReady;

    public RoomViewModel() : this(true) { }

    internal RoomViewModel(bool isHost, HostRoomSettings hostSettings = null, int localId = 0)
    {
        IsHost = isHost;
        HostSettings = hostSettings;
        LocalPlayer = new RoomPlayer(localId, isHost, true, false);
        Players.Add(LocalPlayer);
        ExitCommand = new CuiCommand(TitleFlow.RequestRoomExit);
        BackToRoomCommand = new CuiCommand(TitleFlow.RequestRoomReturn);
        EditPlayerCommand = new CuiCommand(TitleFlow.RequestPlayerProfile, () => !Started);
        RandomizeBackgroundCommand = new CuiCommand(RandomizeBackground, () => !Started);
        EditRouteCommand = new CuiCommand(TitleFlow.RequestRoute);
        CycleMainModeCommand = new CuiCommand(() => Settings.MainMode = Settings.MainMode switch
        {
            GameMode.PvP => GameMode.PvE,
            GameMode.PvE => GameMode.PvPvE,
            _ => GameMode.PvP
        }, () => CanManage);
        CycleAssignmentCommand = new CuiCommand(() => Settings.Assignment = Settings.Assignment switch
        {
            FactionAssignment.PlayerChoice => FactionAssignment.Random,
            FactionAssignment.Random => FactionAssignment.FreeForAll,
            _ => FactionAssignment.PlayerChoice
        }, () => EditAssignment);
        ChooseFactionCommand = new CuiCommand<RoomPlayer>(_ => NextFactionRequested?.Invoke(),
            p => p == LocalPlayer && LocalPlayer.CanChooseFaction);
        CycleModeCommand = new CuiCommand(() => Settings.Mode = Settings.Mode switch
        {
            RotationMode.Default => RotationMode.Custom,
            RotationMode.Custom => RotationMode.Random,
            _ => RotationMode.Default
        }, () => EditMode);
        SimulationCommand = new CuiCommand(() => SimulationRequested?.Invoke(), () => CanStartSimulation);
        EditLoadoutCommand = new CuiCommand(TitleFlow.RequestLoadout);
        EditPluginsCommand = new CuiCommand(TitleFlow.RequestPlugins);
        EditSkillsCommand = new CuiCommand(TitleFlow.RequestSkills);
        EditMagicCommand = new CuiCommand(TitleFlow.RequestMagic);
        EditPlayerStateCommand = new CuiCommand(TitleFlow.RequestPlayerState);
        CycleSpawnCommand = new CuiCommand(() => Settings.SpawnMode = Settings.SpawnMode switch
        {
            EnemySpawnMode.StarterOnly => EnemySpawnMode.SmartAverage,
            EnemySpawnMode.SmartAverage => EnemySpawnMode.Independent,
            _ => EnemySpawnMode.StarterOnly
        }, () => EditSpawns);
        KickCommand = new CuiCommand<RoomPlayer>(p => KickRequested?.Invoke(p),
            p => IsHost && p != null && p.CanKick && Players.Contains(p));
        ActionCommand = new CuiCommand(() =>
        {
            if (IsHost) StartRequested?.Invoke();
            else
            {
                pendingReady = !LocalPlayer.Ready;
                ReadyRequested?.Invoke(pendingReady.Value);
                ActionCommand.RaiseCanExecuteChanged();
            }
        }, () => !Started && (IsHost ? AllReady : !pendingReady.HasValue));
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Settings.MainMode) || e.PropertyName == nameof(Settings.Assignment) || e.PropertyName == nameof(Settings.SpawnMode))
                RefreshRuleControls();
            if (e.PropertyName is nameof(Settings.RoundCount) or nameof(Settings.Mode) or nameof(Settings.IsSimulation))
                RefreshRoundControls();
        };
        Players.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null)
                foreach (RoomPlayer p in e.NewItems) RefreshFactionControl(p);
            ActionCommand.RaiseCanExecuteChanged();
            SimulationCommand.RaiseCanExecuteChanged();
        };
        RefreshFactionControl(LocalPlayer);
    }

    public bool IsHost { get; }
    // In the simulation lobby the room is started, but the host may still change the rules.
    public bool CanManage => IsHost && (!Started || SimLobby);
    public bool ReadOnly => !CanManage;
    // The map mode is fixed while the simulation lobby is open.
    public bool EditMode => CanManage && !SimLobby;
    public bool ViewMode => !EditMode;
    public bool EditAssignment => CanManage && Settings.HasPlayerCombat;
    public bool ViewAssignment => ReadOnly && Settings.HasPlayerCombat;
    public bool EditFactions => CanManage && Settings.UsesFactions;
    public bool ViewFactions => ReadOnly && Settings.UsesFactions;
    public bool EditSpawns => CanManage && Settings.UsesEnemies;
    public bool ViewSpawns => ReadOnly && Settings.UsesEnemies;
    public bool EditLocalTargets => EditSpawns && Settings.SpawnMode != EnemySpawnMode.StarterOnly;
    public bool ViewLocalTargets => ViewSpawns && Settings.SpawnMode != EnemySpawnMode.StarterOnly;
    public bool EditRounds => CanManage && Settings.UsesRoundInput;
    public bool DisplayRounds => !EditRounds;
    // A simulation has no rounds, initial danger or danger cap; the route settings are hidden for it.
    public bool RouteSettings => !Settings.IsSimulation;
    public bool ShowRoundsText => DisplayRounds && RouteSettings;
    public bool EditInitialDanger => CanManage && RouteSettings;
    public bool ViewInitialDanger => ReadOnly && RouteSettings;
    public bool EditUnlockDangerCap => CanManage && RouteSettings;
    public bool ViewUnlockDangerCap => ReadOnly && RouteSettings;
    public bool EditDangerPerRound => CanManage && RouteSettings;
    public bool ViewDangerPerRound => ReadOnly && RouteSettings;
    public bool EditSimUnlimited => CanManage && Settings.IsSimulation;
    public bool ViewSimUnlimited => ReadOnly && Settings.IsSimulation;
    internal bool CanStartSimulation => IsHost && !Started;
    internal bool AllReady => Players.Count >= 2 && Settings.RoundCount > 0 && Players.All(p => p.IsHost || p.Ready);
    internal HostRoomSettings HostSettings { get; }
    public RoomPlayer LocalPlayer { get; }
    public ObservableCollection<RoomPlayer> Players { get; } = [];
    public RoomMatchSettings Settings { get; } = new();
    public bool Started => started;
    private string configStatus = "";
    public string ConfigStatus { get => configStatus; internal set => Set(ref configStatus, value); }
    public string ActionLabel => Started ? CradleNoelsText.cradlenoels_room_started
        : IsHost ? CradleNoelsText.cradlenoels_room_start
        : LocalPlayer.Ready ? CradleNoelsText.cradlenoels_room_unready : CradleNoelsText.cradlenoels_room_ready;
    public string ExitLabel => IsHost ? CradleNoelsText.cradlenoels_room_close : CradleNoelsText.cradlenoels_room_leave;
    public string DetailsLabel => ReadOnly ? CradleNoelsText.cradlenoels_room_view : CradleNoelsText.cradlenoels_room_edit;
    public string RoundsButtonLabel => ReadOnly ? CradleNoelsText.cradlenoels_room_view : CradleNoelsText.cradlenoels_route_rounds;

    internal event Action<RoomPlayer> KickRequested;
    internal event Action<bool> ReadyRequested;
    internal event Action StartRequested;
    internal event Action SimulationRequested;
    internal event Action NextFactionRequested;

    private void RandomizeBackground()
    {
        // Sample all RGB values except the one currently on the nickname.
        int rgb = backgroundRandom.Next(0xFFFFFF);
        LocalPlayer.NicknameBackground = rgb < LocalPlayer.DisplayBackground ? rgb : rgb + 1;
    }

    private void RefreshFactionControl(RoomPlayer p) =>
        p.SetFactionControls(Settings.UsesFactions && Settings.Assignment == FactionAssignment.PlayerChoice, !Started || SimLobby);

    private void RefreshRoundControls()
    {
        OnPropertyChanged(nameof(EditRounds));
        OnPropertyChanged(nameof(DisplayRounds));
        OnPropertyChanged(nameof(ShowRoundsText));
        OnPropertyChanged(nameof(RouteSettings));
        OnPropertyChanged(nameof(RoundsButtonLabel));
        OnPropertyChanged(nameof(EditInitialDanger));
        OnPropertyChanged(nameof(ViewInitialDanger));
        OnPropertyChanged(nameof(EditUnlockDangerCap));
        OnPropertyChanged(nameof(ViewUnlockDangerCap));
        OnPropertyChanged(nameof(EditDangerPerRound));
        OnPropertyChanged(nameof(ViewDangerPerRound));
        OnPropertyChanged(nameof(EditSimUnlimited));
        OnPropertyChanged(nameof(ViewSimUnlimited));
        OnPropertyChanged(nameof(EditMode));
        OnPropertyChanged(nameof(ViewMode));
        ActionCommand.RaiseCanExecuteChanged();
    }

    private void RefreshRuleControls()
    {
        foreach (var player in Players) RefreshFactionControl(player);
        OnPropertyChanged(nameof(EditAssignment));
        OnPropertyChanged(nameof(ViewAssignment));
        OnPropertyChanged(nameof(EditFactions));
        OnPropertyChanged(nameof(ViewFactions));
        OnPropertyChanged(nameof(EditSpawns));
        OnPropertyChanged(nameof(ViewSpawns));
        OnPropertyChanged(nameof(EditLocalTargets)); OnPropertyChanged(nameof(ViewLocalTargets));
        CycleAssignmentCommand.RaiseCanExecuteChanged();
        ChooseFactionCommand.RaiseCanExecuteChanged();
        CycleSpawnCommand.RaiseCanExecuteChanged();
    }

    internal void SetReady(RoomPlayer player, bool ready)
    {
        player.Ready = ready;
        if (player == LocalPlayer && pendingReady == ready) pendingReady = null;
        OnPropertyChanged(nameof(ActionLabel));
        ActionCommand.RaiseCanExecuteChanged();
    }

    // Set by the room session. Changes only notify; the simulation lobby is the started room before the battle.
    private bool simLobby;
    internal bool SimLobby
    {
        get => simLobby;
        set
        {
            if (!Set(ref simLobby, value, nameof(SimLobby))) return;
            OnPropertyChanged(nameof(CanManage));
            OnPropertyChanged(nameof(ReadOnly));
            RefreshRoundControls();
            RefreshRuleControls();
            CycleMainModeCommand.RaiseCanExecuteChanged();
            CycleModeCommand.RaiseCanExecuteChanged();
        }
    }

    internal void MarkStarted(bool value = true)
    {
        if (!Set(ref started, value, nameof(Started))) return;
        pendingReady = null;
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(ReadOnly));
        OnPropertyChanged(nameof(EditRounds));
        OnPropertyChanged(nameof(DisplayRounds));
        OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(DetailsLabel));
        RefreshRoundControls();
        RefreshRuleControls();
        CycleMainModeCommand.RaiseCanExecuteChanged();
        EditPlayerCommand.RaiseCanExecuteChanged();
        RandomizeBackgroundCommand.RaiseCanExecuteChanged();
        CycleModeCommand.RaiseCanExecuteChanged();
        ActionCommand.RaiseCanExecuteChanged();
        SimulationCommand.RaiseCanExecuteChanged();
    }

    public CuiCommand ExitCommand { get; }
    public CuiCommand BackToRoomCommand { get; }
    public CuiCommand EditPlayerCommand { get; }
    public CuiCommand RandomizeBackgroundCommand { get; }
    public CuiCommand EditRouteCommand { get; }
    public CuiCommand CycleMainModeCommand { get; }
    public CuiCommand CycleAssignmentCommand { get; }
    public CuiCommand<RoomPlayer> ChooseFactionCommand { get; }
    public CuiCommand CycleModeCommand { get; }
    public CuiCommand EditLoadoutCommand { get; }
    public CuiCommand EditPluginsCommand { get; }
    public CuiCommand EditSkillsCommand { get; }
    public CuiCommand EditMagicCommand { get; }
    public CuiCommand EditPlayerStateCommand { get; }
    public CuiCommand CycleSpawnCommand { get; }
    public CuiCommand<RoomPlayer> KickCommand { get; }
    public CuiCommand ActionCommand { get; }
    public CuiCommand SimulationCommand { get; }
}

internal sealed class RoomPlayer : CuiViewModel
{
    private string nickname = "";
    private bool ready;
    private int skinIndex;
    private int? nicknameBackground;

    internal RoomPlayer(int id, bool isHost, bool isLocal, bool canKick)
    {
        Id = id;
        IsHost = isHost;
        IsLocal = isLocal;
        CanKick = canKick;
    }

    internal int Id { get; }
    internal bool IsHost { get; }
    public bool IsLocal { get; }
    public bool CanKick { get; }
    public string Nickname
    {
        get => nickname;
        set
        {
            var name = value ?? "";
            if (Set(ref nickname, name.Length > 16 ? name.Substring(0, 16) : name))
                OnPropertyChanged(nameof(Name));
        }
    }

    private int randomBackground;
    internal int RandomBackground
    {
        get => randomBackground;
        set { if (Set(ref randomBackground, value)) OnPropertyChanged(nameof(DisplayBackground)); }
    }
    internal int DisplayBackground => NicknameBackground ?? RandomBackground;

    internal int? NicknameBackground
    {
        get => nicknameBackground;
        set
        {
            if (value is < 0 or > 0xFFFFFF) throw new ArgumentOutOfRangeException(nameof(value));
            if (!Set(ref nicknameBackground, value)) return;
            OnPropertyChanged(nameof(BackgroundHex));
            OnPropertyChanged(nameof(DisplayBackground));
        }
    }

    public string BackgroundHex
    {
        get => NicknameBackground.HasValue ? $"#{NicknameBackground.Value:X6}" : "";
        set
        {
            string hex = (value ?? "").Trim();
            if (hex.Length == 0) { NicknameBackground = null; return; }
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out int rgb)) NicknameBackground = rgb;
        }
    }

    private int faction;
    private bool canChooseFaction;
    private bool showFaction;
    internal int PreferredFaction { get; set; } = 1;
    internal int Faction
    {
        get => faction;
        set { if (Set(ref faction, value)) OnPropertyChanged(nameof(FactionLabel)); }
    }
    public string FactionLabel => $"{CradleNoelsText.cradlenoels_faction} {Faction}";
    public bool CanChooseFaction => canChooseFaction;
    public bool ShowFaction => showFaction;
    internal void SetFactionControls(bool visible, bool editable)
    {
        Set(ref canChooseFaction, visible && editable && IsLocal, nameof(CanChooseFaction));
        Set(ref showFaction, visible && !CanChooseFaction, nameof(ShowFaction));
    }

    public bool Ready
    {
        get => ready;
        internal set { if (Set(ref ready, value)) OnPropertyChanged(nameof(Mark)); }
    }
    internal const string ReadyMark = "√";
    public string Mark => IsHost ? "★" : Ready ? ReadyMark : "";
    public int SkinIndex
    {
        get => skinIndex;
        internal set { if (Set(ref skinIndex, Math.Clamp(value, 0, NoelSkins.Count - 1))) OnPropertyChanged(nameof(SkinName)); }
    }
    public string Name => !string.IsNullOrWhiteSpace(Nickname) ? Nickname.Trim()
        : IsLocal ? CradleNoelsText.cradlenoels_room_you : IsHost ? Role : $"{Role} {Id}";
    public string SkinName => NoelSkins.DisplayName(SkinIndex);
    public string Role => IsHost ? CradleNoelsText.cradlenoels_room_host : CradleNoelsText.cradlenoels_room_guest;
    internal void CycleSkin(int direction) => SkinIndex = (SkinIndex + direction + NoelSkins.Count) % NoelSkins.Count;
}
