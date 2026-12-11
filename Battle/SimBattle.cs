using System;
using System.Collections.Generic;
using System.Linq;
using CradleNoels.Network;
using CradleNoels.Room.Lobby;
using evt;
using nel;
using nel.mgm.smncr;
using PixelLiner.PixelLinerLib;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The garage simulator as a multiplayer round. The host builds the file and confirms it; the room agrees on it; every player
/// gets a spawn; then all machines run the same battle. Everything here does nothing unless a simulation match is running (<see cref="Active"/>).
/// </summary>
internal static class SimBattle
{
    internal enum SpawnKind { Default, Faction, Player }

    /// <summary>Which spawn the host is placing: the default, one faction (its number), or one player (its id).</summary>
    internal readonly struct SpawnTarget
    {
        internal readonly SpawnKind Kind;
        internal readonly int Id;
        internal SpawnTarget(SpawnKind kind, int id) { Kind = kind; Id = id; }
    }

    private static RoomSession session;
    private static M2LpUiSmnCreator lp;
    private static SmncFileContainer files;
    private static SimStartInfo queued;
    private static bool applying, applied, opened;
    private static Rect area;
    private static SimPoint ownSpawn;
    private static float startRows;
    private static int danger;
    private static uint weather, seed;
    private static SimPoint? fileStart;
    private static SimPoint? defaultPoint;
    private static readonly Dictionary<int, SimPoint> factionPoints = new();
    private static readonly Dictionary<int, SimPoint> playerPoints = new();
    private static int receivedRevision = -1;
    // The room the personal spawns belong to: player ids start over in a new one.
    private static string pointsRoom;
    // Kept across matches: the file the host confirmed last is selected again in the file list.
    private static int lastIndex = -1;
    private static bool selectedLast;
    // The map the host confirmed last; a later match publishes it again, so the lobby starts with it.
    private static byte[] confirmedFile;
    private static int confirmedDanger;
    private static uint confirmedWeather, confirmedSeed;

    /// <summary>The simulator screen that belongs to this match; set when its creator builds its boxes.</summary>
    internal static UiSmnCreator Creator { get; set; }
    internal static bool Active => session != null;
    internal static RoomSession Session => session;
    internal static bool IsHost => session?.Room.IsHost == true;
    internal static bool Applied => applied;
    internal static bool Applying => applying;
    internal static Rect Area => area;
    internal static uint Weather => weather;
    internal static bool Synced => session != null && receivedRevision >= 0 && receivedRevision == session.SimRevision;
    /// <summary>Real sides: factions exist and a player is not on their own.</summary>
    internal static bool HasSides => session != null && session.Room.Settings.UsesFactions && !session.Room.Settings.FreeForAll;
    internal static SimPoint FallbackPoint => defaultPoint ?? fileStart ?? default;

    internal static void Begin(RoomSession started)
    {
        session = started;
        if (started.Room.IsHost && started.RoomId != pointsRoom)
        {
            playerPoints.Clear();
            pointsRoom = started.RoomId;
        }
        applying = applied = opened = false;
        area = default;
        lp = null;
        queued = null;
        files = null;
        Creator = null;
        selectedLast = false;
        receivedRevision = -1;
        session.SimChanged += SimBattlePanel.Redraw;
        session.SimFileReceived += OnFileReceived;
        session.SimStarted += OnStarted;
    }

    /// <summary>Ends the simulation match. The host's files are kept for the next match.</summary>
    internal static void End()
    {
        if (session == null) return;
        if (IsHost && files != null) SimStore.Save(files.Select(Serialize).ToList());
        session.SimChanged -= SimBattlePanel.Redraw;
        session.SimFileReceived -= OnFileReceived;
        session.SimStarted -= OnStarted;
        SimBattlePanel.Close();
        session = null;
        lp = null;
        files = null;
        queued = null;
        Creator = null;
        applied = applying = opened = false;
    }

    /// <summary>Starts the simulator screen of the match: the game's own file list opens for the host, the guests get the panel.</summary>
    internal static void Open()
    {
        if (session == null || opened) return;
        opened = true;
        EV.setEventContent("__cradlenoels_sim", "SMNCREATOR TARGET_SCRIPT\nSMNCREATOR PREPARE SmnC_garage __cradlenoels_sim_done 0\n");
        EV.setEventContent("__cradlenoels_sim_done", "// the simulation is over\n");
        EV.stack("__cradlenoels_sim");
    }

    /// <summary>The host's files are loaded from the store when its file list is empty.</summary>
    internal static void PrepareFiles(UiSmnCreator creator)
    {
        files = creator.getFilesVector();
        if (!IsHost || files == null || files.Count > 0) return;
        foreach (var bytes in SimStore.Load())
        {
            var file = Parse(bytes, creator.M2D);
            if (file != null) files.Add(file);
        }
    }

    /// <summary>Host: the battle confirm was accepted. Serializes the file, opens it for the room and shows the panel.</summary>
    internal static void Confirm(UiSmncBattleConfirm confirm)
    {
        var file = confirm.CurFile;
        confirm.Record();
        danger = confirm.UiDg != null ? file.dangerousness : 0;
        weather = confirm.UiDg != null ? file.weather_bits : 0u;
        seed = file.rand_seed != 0 ? file.rand_seed ^ 3413251945u : X.xors();
        fileStart = StartOf(file);
        int index = files == null ? -1 : files.IndexOf(file);
        // Spawns are offsets inside one map: another file starts without them.
        if (index < 0 || index != lastIndex)
        {
            defaultPoint = null;
            factionPoints.Clear();
            playerPoints.Clear();
        }
        if (index >= 0) lastIndex = index;
        byte[] bytes = Serialize(file);
        if (files != null) SimStore.Save(files.Select(Serialize).ToList());
        confirmedFile = bytes;
        confirmedDanger = danger;
        confirmedWeather = weather;
        confirmedSeed = file.rand_seed;
        session.OpenSim(bytes);
        confirm.deactivate();
        SimBattlePanel.Enter();
    }

    /// <summary>Host: the lobby of a new match opens with the map confirmed earlier, if there is one.</summary>
    internal static void Republish()
    {
        if (!IsHost || confirmedFile == null || session.SimOpen) return;
        danger = confirmedDanger;
        weather = confirmedWeather;
        seed = confirmedSeed != 0 ? confirmedSeed ^ 3413251945u : X.xors();
        session.OpenSim(confirmedFile);
    }

    /// <summary>Host: spawns are placed on the map confirmed last, whatever the editor had open since.</summary>
    internal static void SelectConfirmed(UiSmnCreator creator)
    {
        if (!IsHost || confirmedFile == null || files == null || lastIndex < 0 || lastIndex >= files.Count) return;
        creator.CurFile = files[lastIndex];
    }

    /// <summary>Host: once per match, the file confirmed last is the current one again.</summary>
    internal static void SelectLast(UiSmnCreator creator)
    {
        if (selectedLast || !IsHost || files == null || lastIndex < 0 || lastIndex >= files.Count) return;
        selectedLast = true;
        creator.CurFile = files[lastIndex];
    }

    /// <summary>Host: starts the battle once every guest is ready. Each player's spawn is their own, else their faction's, else the default.</summary>
    internal static void StartSim()
    {
        if (!IsHost || !session.AllSimReady) return;
        var spawns = new Dictionary<int, SimPoint>();
        foreach (var player in session.Room.Players) spawns[player.Id] = ResolveSpawn(player);
        session.StartSim(danger, weather, seed, FallbackPoint, spawns);
    }

    /// <summary>The spawn a player will get when the battle starts.</summary>
    internal static SimPoint ResolveSpawn(RoomPlayer player)
    {
        if (playerPoints.TryGetValue(player.Id, out var own)) return own;
        if (HasSides && player.Faction >= 1 && factionPoints.TryGetValue(player.Faction, out var faction)) return faction;
        return FallbackPoint;
    }

    /// <summary>The point shown for a faction: its own, else the default.</summary>
    internal static SimPoint FactionPoint(int faction) => factionPoints.TryGetValue(faction, out var p) ? p : FallbackPoint;

    internal static SimPoint? ExplicitPoint(SpawnTarget target) => target.Kind switch
    {
        SpawnKind.Faction => factionPoints.TryGetValue(target.Id, out var f) ? f : (SimPoint?)null,
        SpawnKind.Player => playerPoints.TryGetValue(target.Id, out var p) ? p : (SimPoint?)null,
        _ => defaultPoint
    };

    /// <summary>The point the placement starts from: the explicit one, else what the target falls back to.</summary>
    internal static SimPoint CurrentPoint(SpawnTarget target) => ExplicitPoint(target) ?? FallbackPoint;

    internal static void SetPoint(SpawnTarget target, SimPoint point)
    {
        switch (target.Kind)
        {
            case SpawnKind.Faction: factionPoints[target.Id] = point; break;
            case SpawnKind.Player: playerPoints[target.Id] = point; break;
            default: defaultPoint = point; break;
        }
    }

    /// <summary>Host: the file's own start point, as the default placement. Null when the file has none.</summary>
    private static SimPoint? StartOf(SmncFile file)
    {
        var start = file.FindStgo("_smnc_generate_pr", out _);
        return start.valid ? new SimPoint { X = (short)start.x, Y = (short)start.y } : null;
    }

    /// <summary>Called when the match is ready: the file has been applied (both sides) and the local player has its spawn.</summary>
    private static void OnStarted(SimStartInfo info)
    {
        queued = info;
    }

    /// <summary>Applies a queued start. Runs from the creator's run loop, never from inside a button callback.</summary>
    internal static void Pump()
    {
        var info = queued;
        if (info == null || Creator == null) return;
        queued = null;
        Apply(info);
    }

    private static void Apply(SimStartInfo info)
    {
        var creator = Creator;
        var file = Parse(info.File, creator.M2D);
        if (file == null)
        {
            Plugin.Logger.LogWarning("The simulated battle file could not be read.");
            return;
        }
        SimRules.Close(restorePanel: false);
        lp = creator.LpArea;
        file.use_seed = info.Seed;
        file.openFile();
        lp.initFile(file);
        lp.Reader.fatal_key = null;
        lp.abortable_smnc = false;
        danger = info.Danger;
        weather = info.Weather;
        applying = true;
        try { creator.deactivate(); }
        finally { applying = false; }
        area = new Rect(lp.mapx, lp.mapy, lp.mapw, lp.maph);
        ownSpawn = info.Spawn;
        var start = file.FindStgo("_smnc_generate_pr", out _);
        startRows = start.valid ? start.rows : 0f;
        MoveTo(lp.Mp.Pr as PR, ownSpawn);
        applied = true;
        Plugin.Logger.LogInfo($"Simulated battle applied, spawn {ownSpawn.X},{ownSpawn.Y}.");
    }

    /// <summary>Called when the simulated summoner opens on the fight start: the file's own enemies (none when staged), then the player on its spawn.</summary>
    internal static void OpenSummoner(PRNoel pr, bool spawnEnemies)
    {
        if (!applied || lp == null) return;
        CradleLoader.CLAPI.Game.Battles.SetStaged(lp, !spawnEnemies);
        CradleLoader.CLAPI.Game.Battles.SetQuietVictory(lp);
        if (!lp.openSummoner(danger, weather)) Plugin.Logger.LogWarning("The simulated battle could not be opened.");
        MoveTo(pr, ownSpawn);
    }

    private static void MoveTo(PR pr, SimPoint point)
    {
        if (pr == null || lp == null) return;
        pr.setTo(lp.mapx + point.X + 0.5f, lp.mapy + point.Y + startRows - pr.sizey);
    }

    private static void OnFileReceived(byte[] bytes, int revision)
    {
        receivedRevision = revision;
        SimBattlePanel.Redraw();
    }

    internal static byte[] Serialize(SmncFile file)
    {
        var ba = new ByteArray(0u);
        ba.writeMultiByte(SmncFile.local_file_header, "utf-8");
        ba.writeByte(14);
        file.writeBinaryTo(ba);
        var bytes = new byte[(int)ba.position];
        Array.Copy(ba.bytes, bytes, bytes.Length);
        return bytes;
    }

    private static SmncFile Parse(byte[] bytes, NelM2DBase m2d)
    {
        SmncFile result = null;
        SmncFile.readFromFile(new ByteArray(bytes), m2d, (file, error) =>
        {
            if (file == null) Plugin.Logger.LogWarning("Reading a simulator file: " + error);
            result = file;
        });
        return result;
    }
}
