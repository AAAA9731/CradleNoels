using System;
using System.Collections.Specialized;
using System.Linq;
using CradleLoader;
using CradleNoels.Shadow;
using evt;
using m2d;
using nel;
using nel.mgm;
using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>
/// Owns the room session once the match has started, so it outlives the title scene, and runs the pre-fight sequence:
/// every player is placed at their spawn inside a tight box, each reports that the world is loaded, the host starts a shared
/// countdown, and when it ends the box grows to the whole battlefield.
/// </summary>
internal static class MatchFlow
{
    private enum Phase { None, Loading, Countdown, Fight }

    internal const int CountdownSeconds = 5;
    internal const int RoundSeconds = 180;
    private const float PoseInterval = 1f / 20f;
    private const int SettleFrames = 45;
    private const int MapRetryFrames = 300;

    private static RoomSession session;
    private static bool previousRunInBackground;
    private static Phase phase;
    private static RoomBattlefield field;
    private static BattleArena arena;
    private static UiMgmTimer timer;
    private static bool worldStarted, placed, reported, warnedEvent;
    private static int framesInWorld, framesSincePlaced, framesWrongMap;
    private static float nextPose, countdownEnd;
    private static (int countdown, int round)? pendingBegin;

    internal static bool Active => session != null;
    internal static RoomBattlefield Field => @field;
    internal static string PhaseName => phase.ToString();

    internal static void Install()
    {
        var host = new GameObject("CradleNoelsMatch");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.AddComponent<MatchDriver>();
        CLAPI.Game.Callbacks.WorldStarted += (_, _) => { if (Active) worldStarted = true; };
        // Back at the title screen the match is over, however it ended.
        CLAPI.Game.Callbacks.WorldEnded += (_, _) => { if (Active && worldStarted) Stop(); };
    }

    /// <summary>Takes over the started room. Call before the title scene starts the game, and before it is destroyed.</summary>
    internal static void Begin(RoomSession started, bool restoreRunInBackground)
    {
        Stop();
        session = started;
        previousRunInBackground = restoreRunInBackground;
        phase = Phase.Loading;
        worldStarted = placed = reported = warnedEvent = false;
        framesInWorld = framesSincePlaced = framesWrongMap = 0;
        pendingBegin = null;
        nextPose = 0f;

        var room = session.Room;
        var settings = room.Settings;
        try
        {
            field = settings.PreviewRotation(RoomBattlefield.Load()).RoundAt(0).Map;
            arena = new BattleArena(field.Bounds);
        }
        catch (Exception ex)
        {
            // Without a battlefield the match still syncs players; it just starts in the default map and has no limits.
            Plugin.Logger.LogWarning("Choosing the battlefield: " + ex.Message);
            field = null;
            arena = null;
        }

        ShadowNoels.Clear();
        ShadowNoels.Active = true;
        ShadowNoels.ShowFactions = settings.UsesFactions;
        ShadowNoels.LocalProfile = ProfileOf(room.LocalPlayer);
        ShadowNoels.AreOpponents = (a, b) => settings.MainMode != GameMode.PvE && (!settings.UsesFactions || a != b);
        foreach (var player in room.Players.Where(p => !p.IsLocal)) ShadowNoels.Add(player.Id, ProfileOf(player));
        room.Players.CollectionChanged += PlayersChanged;
        session.PoseReceived += ShadowNoels.Receive;
        session.BeginReceived += OnBegin;
    }

    /// <summary>Resets the game state for a new game; it then starts in the battlefield's map instead of the opening (see <see cref="ApplyFirstMap"/>).</summary>
    internal static void PrepareNewGame() => COOK.clear();

    /// <summary>Called after the game sets up a new game: while a match is pending, its first map is the battlefield.</summary>
    internal static void ApplyFirstMap()
    {
        if (session != null && field != null) COOK.first_map_key = field.MapKey;
    }

    internal static void Stop()
    {
        if (session == null) return;
        var ending = session;
        session = null;
        phase = Phase.None;
        if (ending.Room != null) ending.Room.Players.CollectionChanged -= PlayersChanged;
        ending.PoseReceived -= ShadowNoels.Receive;
        ending.BeginReceived -= OnBegin;
        ending.Dispose();
        if (timer != null)
        {
            try { timer.destruct(); }
            catch (Exception ex) { Plugin.Logger.LogDebug("Closing the timer: " + ex.Message); }
            timer = null;
        }
        arena = null;
        field = null;
        ShadowNoels.Clear();
        ShadowNoels.Active = false;
        ShadowNoels.ShowFactions = false;
        UnityEngine.Application.runInBackground = previousRunInBackground;
    }

    private static ShadowNoelProfile ProfileOf(RoomPlayer p) => new()
    {
        Nickname = p.Nickname, Skin = p.SkinIndex, Faction = p.Faction, BackgroundRgb = p.DisplayBackground
    };

    private static void PlayersChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (session == null) return;
        // A roster update reorders rows with Move; the players are the same ones, so nothing changes for the puppets.
        if (e.Action == NotifyCollectionChangedAction.Move) return;
        if (e.OldItems != null) foreach (RoomPlayer p in e.OldItems) ShadowNoels.Remove(p.Id);
        if (e.NewItems != null) foreach (RoomPlayer p in e.NewItems.OfType<RoomPlayer>().Where(p => !p.IsLocal)) ShadowNoels.Add(p.Id, ProfileOf(p));
    }

    private static void OnBegin(int countdown, int round) => pendingBegin = (countdown, round);

    internal static void Tick()
    {
        if (session == null) return;
        session.Poll();
        if (session.End != RoomEnd.None)
        {
            Plugin.Logger.LogInfo("The room connection ended: " + session.End);
            Stop();
            return;
        }

        var local = ShadowNoels.LocalPlayer;
        if (local == null || local.destructed || local.Mp == null)
        {
            placed = false;
            framesInWorld = 0;
            return;
        }
        framesInWorld++;

        if (field != null && local.Mp.key != field.MapKey)
        {
            // New games start in the battlefield's map; this only covers the game having started somewhere else.
            if (worldStarted && ++framesWrongMap >= MapRetryFrames)
            {
                framesWrongMap = 0;
                CLAPI.Game.World.ChangeMap(field.MapKey);
            }
            return;
        }
        framesWrongMap = 0;

        if (!placed && arena != null) Place(local);
        else if (!placed) placed = true;
        framesSincePlaced++;

        if (arena != null) arena.Tick(local, Time.unscaledDeltaTime);
        SendPose(local);
        Advance();
    }

    private static void Place(PRNoel local)
    {
        var room = session.Room;
        var spawn = SpawnPlan.For(field, room.Settings, room.Players.ToList(), room.LocalPlayer.Id, local.Mp);
        local.setTo(spawn.x, spawn.y);
        local.Phy?.killSpeedForce(true, true, true, true, true);
        arena.Enclose(spawn);
        placed = true;
        framesSincePlaced = 0;
    }

    private static void SendPose(PRNoel local)
    {
        if (Time.unscaledTime < nextPose) return;
        nextPose = Time.unscaledTime + PoseInterval;
        var snapshot = NoelSnapshot.Capture(local);
        if (snapshot != null) session.SendPose(snapshot);
    }

    private static void Advance()
    {
        switch (phase)
        {
            case Phase.Loading:
                if (!reported && framesSincePlaced >= SettleFrames)
                {
                    if (EV.isActive())
                    {
                        if (!warnedEvent && framesSincePlaced >= 600)
                        {
                            warnedEvent = true;
                            Plugin.Logger.LogWarning("An event is still running in the battle map; the match waits for it to end.");
                        }
                        break;
                    }
                    reported = true;
                    session.MarkLoaded();
                }
                if (reported && session.Room.IsHost && session.AllLoaded)
                {
                    session.SendBegin(CountdownSeconds, RoundSeconds);
                    StartCountdown(CountdownSeconds, RoundSeconds);
                }
                else if (pendingBegin.HasValue && reported)
                {
                    StartCountdown(pendingBegin.Value.countdown, pendingBegin.Value.round);
                }
                break;
            case Phase.Countdown:
                if (timer != null ? timer.isMainGame() : Time.unscaledTime >= countdownEnd)
                {
                    phase = Phase.Fight;
                    arena?.Expand();
                }
                break;
        }
    }

    private static void StartCountdown(int countdown, int round)
    {
        pendingBegin = null;
        phase = Phase.Countdown;
        try
        {
            timer ??= new UiMgmTimer(M2DBase.Instance as NelM2DBase, "-CradleNoels-Timer");
            timer.activate(round, countdown);
        }
        catch (Exception ex)
        {
            // The timer is only the display; the fight starts after the same delay without it.
            Plugin.Logger.LogWarning("Starting the countdown timer: " + ex.Message);
            timer = null;
            countdownEnd = Time.unscaledTime + countdown;
        }
    }
}
