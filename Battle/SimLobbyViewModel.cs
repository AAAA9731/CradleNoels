using System.Collections.Generic;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Network;
using CradleNoels.Room.Lobby;

namespace CradleNoels.Battle;

/// <summary>
/// The values and commands of the simulation lobby window. It reads the room session through <see cref="SimBattle.Session"/>.
/// <see cref="Refresh"/> recomputes every value; the window is rebuilt after it, so the properties are plain.
/// </summary>
internal sealed class SimLobbyViewModel : CuiViewModel
{
    private static RoomSession Session => SimBattle.Session;

    public SimLobbyViewModel()
    {
        ActionCommand = new CuiCommand(() =>
        {
            if (SimBattle.IsHost) SimBattle.StartSim();
            else Session.SetSimReady(!IsLocalReady(Session));
        }, () => Session is { SimOpen: true } && (SimBattle.IsHost ? Session.AllSimReady : SimBattle.Synced));
        SyncCommand = new CuiCommand(() => Session.RequestSimFile(), () => Session is { SimOpen: true });
        ExitCommand = new CuiCommand(() =>
        {
            if (SimBattle.IsHost) SimBattlePanel.AskReturnToRoom();
            else SimBattlePanel.AskLeave();
        });
        EditMapCommand = new CuiCommand(SimBattlePanel.EditMap, () => SimBattle.IsHost);
        RulesCommand = new CuiCommand(SimRules.Open);
        PlaceDefaultCommand = new CuiCommand(
            () => SimBattlePanel.Place(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Default, 0)), CanPlace);
        PlaceCommand = new CuiCommand<SimLobbyRow>(
            row => SimBattlePanel.Place(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Player, row.Player.Id)), _ => CanPlace());
        PlaceFactionCommand = new CuiCommand<SimFactionRow>(
            row => SimBattlePanel.Place(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Faction, row.Faction)), _ => CanPlace());
    }

    public CuiCommand ActionCommand { get; }
    public CuiCommand SyncCommand { get; }
    public CuiCommand ExitCommand { get; }
    public CuiCommand EditMapCommand { get; }
    public CuiCommand RulesCommand { get; }
    public CuiCommand PlaceDefaultCommand { get; }
    public CuiCommand<SimLobbyRow> PlaceCommand { get; }
    public CuiCommand<SimFactionRow> PlaceFactionCommand { get; }

    public bool IsHost { get; private set; }
    public bool IsGuest => !IsHost;
    public bool ShowDefaultSpawn { get; private set; }
    public bool ShowFactionSpawns { get; private set; }
    public List<SimLobbyRow> Players { get; private set; } = [];
    public List<SimFactionRow> Factions { get; private set; } = [];
    public string ReadyText { get; private set; } = "";
    public string DefaultPoint { get; private set; } = "";
    public string MapState { get; private set; } = "";
    public string ExitLabel { get; private set; } = "";
    public string Hint { get; private set; } = "";
    public string ActionLabel { get; private set; } = "";

    /// <summary>Recomputes every value from the room session. The window is rebuilt from them afterwards.</summary>
    internal void Refresh()
    {
        var s = Session;
        IsHost = SimBattle.IsHost;
        ExitLabel = IsHost ? CradleNoelsText.cradlenoels_sim_toroom : CradleNoelsText.cradlenoels_sim_leave;
        ActionLabel = IsHost ? CradleNoelsText.cradlenoels_sim_start
            : IsLocalReady(s) ? CradleNoelsText.cradlenoels_sim_unready : CradleNoelsText.cradlenoels_sim_ready;
        bool open = s is { SimOpen: true };
        ShowDefaultSpawn = open && IsHost;
        ShowFactionSpawns = open && IsHost && SimBattle.HasSides;
        Players = s == null ? [] : s.Room.Players.Select(p => new SimLobbyRow(p,
            SimBattle.HasSides ? p.FactionLabel : "",
            StatusOf(s, p),
            open && IsHost,
            open && IsHost ? SpawnOf(p) : "")).ToList();
        var factions = new List<SimFactionRow>();
        if (ShowFactionSpawns)
        {
            for (int f = 1; f <= s.Room.Settings.FactionCount; f++)
                factions.Add(new SimFactionRow(f, Letter(f) + "  " + Coord(SimBattle.FactionPoint(f))));
        }
        Factions = factions;
        DefaultPoint = ShowDefaultSpawn ? Coord(SimBattle.CurrentPoint(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Default, 0))) : "";
        ReadyText = open
            ? CradleNoelsText.cradlenoels_sim_readytitle.Replace("&1", (s.SimReady.Count + 1).ToString()).Replace("&2", s.Room.Players.Count.ToString())
            : "";
        if (IsHost)
        {
            MapState = open ? CradleNoelsText.cradlenoels_sim_map_chosen : CradleNoelsText.cradlenoels_sim_map_none;
            Hint = open ? CradleNoelsText.cradlenoels_sim_readyhint : CradleNoelsText.cradlenoels_sim_choosefirst;
        }
        else if (!open) MapState = Hint = CradleNoelsText.cradlenoels_sim_noroom;
        else
        {
            MapState = SimBattle.Synced ? CradleNoelsText.cradlenoels_sim_synced : CradleNoelsText.cradlenoels_sim_unsynced;
            Hint = SimBattle.Synced ? CradleNoelsText.cradlenoels_sim_readyhint1 : CradleNoelsText.cradlenoels_sim_syncfirst;
        }
    }

    private static bool CanPlace() => SimBattle.IsHost && Session is { SimOpen: true };

    private static bool IsLocalReady(RoomSession s) => s != null && s.SimReady.Contains(s.Room.LocalPlayer.Id);

    private static string StatusOf(RoomSession s, RoomPlayer player)
    {
        if (player.IsHost) return CradleNoelsText.cradlenoels_room_host;
        return s.SimReady.Contains(player.Id) ? CradleNoelsText.cradlenoels_sim_status_ready : CradleNoelsText.cradlenoels_sim_status_waiting;
    }

    /// <summary>A player's spawn as shown: the point the battle will use, and where it comes from (own, team or default).</summary>
    private static string SpawnOf(RoomPlayer player)
    {
        var point = SimBattle.ResolveSpawn(player);
        string source;
        if (SimBattle.ExplicitPoint(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Player, player.Id)).HasValue)
            source = CradleNoelsText.cradlenoels_sim_src_own;
        else if (SimBattle.HasSides && player.Faction >= 1
            && SimBattle.ExplicitPoint(new SimBattle.SpawnTarget(SimBattle.SpawnKind.Faction, player.Faction)).HasValue)
            source = CradleNoelsText.cradlenoels_sim_src_faction;
        else source = CradleNoelsText.cradlenoels_sim_src_default;
        return Coord(point) + "  ·  " + source;
    }

    private static string Coord(SimPoint p) => $"( {p.X}, {p.Y} )";

    private static string Letter(int faction) => ((char)('A' + faction - 1)).ToString();
}

/// <summary>One player row of the lobby's list.</summary>
internal sealed class SimLobbyRow
{
    internal SimLobbyRow(RoomPlayer player, string faction, string status, bool showSpawn, string spawn)
    {
        Player = player;
        Name = player.Name;
        Faction = faction;
        Status = status;
        ShowSpawn = showSpawn;
        Spawn = spawn;
    }

    internal RoomPlayer Player { get; }
    public string Name { get; }
    public string Faction { get; }
    public string Status { get; }
    public bool ShowSpawn { get; }
    public string Spawn { get; }
}

/// <summary>One faction's default spawn row of the host's list.</summary>
internal sealed class SimFactionRow
{
    internal SimFactionRow(int faction, string label)
    {
        Faction = faction;
        Label = label;
    }

    internal int Faction { get; }
    public string Label { get; }
}
