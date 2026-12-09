using System;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using CradleLoader;
using CradleLoader.DevConsole;
using CradleNoels.Shadow;
using evt;
using m2d;
using nel;
using nel.mgm;
using UnityEngine;
using XX;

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
    private static bool matchWorld;
    private static string pendingExit, titleNotice;
    private static int titleNoticeFrames;
    private static readonly System.Collections.Generic.Queue<(int from, int hp, int mp)> incomingHits = new();
    private static readonly System.Collections.Generic.Dictionary<int, float> lastHitSent = new();
    private const float HitInterval = 0.2f;

    internal static bool Active => session != null;

    /// <summary>
    /// True from the start of a match until its world is left, also after the match itself has ended (everyone left): the world is
    /// still a throwaway game that must not be saved, and still has no map, story or bench.
    /// </summary>
    internal static bool InMatchWorld => matchWorld;

    /// <summary>A match with no enemies (pure PvP) has no battle points and no mana plants to start a fight with.</summary>
    internal static bool NoEnemies => session?.Room != null && !session.Room.Settings.UsesEnemies;
    internal static RoomBattlefield Field => @field;
    internal static string PhaseName => phase.ToString();

    internal static void Install()
    {
        MatchDriver.Ensure();
        CLAPI.Game.Callbacks.WorldStarted += (_, _) =>
        {
            MatchDriver.Ensure();
            if (Active) worldStarted = true;
        };
        // Back at the title screen the match is over, however it ended.
        CLAPI.Game.Callbacks.WorldEnded += (_, _) =>
        {
            if (!worldStarted) return;
            if (Active) Stop("the world ended");
            matchWorld = false;
        };
    }

    /// <summary>Takes over the started room. Call before the title scene starts the game, and before it is destroyed.</summary>
    internal static void Begin(RoomSession started, bool restoreRunInBackground)
    {
        Stop("a new match began");
        MatchDriver.Ensure();
        session = started;
        matchWorld = true;
        incomingHits.Clear();
        lastHitSent.Clear();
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
        session.HitReceived += OnHit;
        Plugin.Logger.LogInfo($"Match begins: {(room.IsHost ? "host" : "client")}, {room.Players.Count} players, battlefield {field?.MapKey ?? "none"}.");
    }

    /// <summary>Resets the game state for a new game; it then starts in the battlefield's map instead of the opening (see <see cref="ApplyFirstMap"/>).</summary>
    internal static void PrepareNewGame() => COOK.clear();

    /// <summary>Called after the game sets up a new game: while a match is pending, its first map is the battlefield.</summary>
    internal static void ApplyFirstMap()
    {
        if (session != null && field != null) COOK.first_map_key = field.MapKey;
    }

    /// <summary>
    /// Ends a match that cannot go on (everyone left, or the room closed): the session is closed now, and on the next frame the game
    /// goes back to the title screen, where a dialog tells the player why.
    /// </summary>
    private static void EndMatch(string reason, string notice)
    {
        Stop(reason);
        pendingExit = notice;
    }

    private static void ExitToTitle(string notice)
    {
        titleNotice = notice;
        titleNoticeFrames = 0;
        try
        {
            if (M2DBase.Instance is NelM2DBase game) game.quitGame("SceneTitle");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("Returning to the title screen: " + ex.Message);
            Notify(notice);
            titleNotice = null;
        }
    }

    /// <summary>Called every title-screen frame: once the title has settled, shows the reason the last match ended.</summary>
    internal static void ShowTitleNotice()
    {
        if (titleNotice == null || ++titleNoticeFrames < 30) return;
        string text = titleNotice;
        titleNotice = null;
        try
        {
            // The loader's one-button notice is internal; its public confirm dialog is the fallback.
            var notice = typeof(CradleLoader.UI.CuiDialog).GetMethod("Notice",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (notice != null) notice.Invoke(null, new object[] { text, null, null });
            else CradleLoader.UI.CuiDialog.Confirm(text, null);
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogWarning("Showing the match result: " + (ex.InnerException ?? ex).Message);
        }
    }

    /// <summary>Ends the match. The world stays as it is (see <see cref="InMatchWorld"/>).</summary>
    internal static void Stop(string reason)
    {
        if (session == null) return;
        Plugin.Logger.LogInfo("Match stopped: " + reason);
        var ending = session;
        session = null;
        phase = Phase.None;
        if (ending.Room != null) ending.Room.Players.CollectionChanged -= PlayersChanged;
        ending.PoseReceived -= ShadowNoels.Receive;
        ending.BeginReceived -= OnBegin;
        ending.HitReceived -= OnHit;
        ending.Dispose();
        CloseTimer();
        arena?.Unbind();
        arena = null;
        field = null;
        ShadowNoels.Clear();
        ShadowNoels.Active = false;
        ShadowNoels.ShowFactions = false;
        UnityEngine.Application.runInBackground = previousRunInBackground;
    }

    /// <summary>The countdown timer is only the lead-in; once the fight begins it is taken off the screen.</summary>
    private static void CloseTimer()
    {
        if (timer == null) return;
        try { timer.destruct(); }
        catch (Exception ex) { Plugin.Logger.LogDebug("Closing the timer: " + ex.Message); }
        timer = null;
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
        bool someoneLeft = false;
        if (e.OldItems != null)
        {
            foreach (RoomPlayer p in e.OldItems)
            {
                ShadowNoels.Remove(p.Id);
                if (p.IsLocal) continue;
                someoneLeft = true;
                Notify(string.Format(Localization.CradleNoelsText.cradlenoels_match_player_left, p.Nickname));
            }
        }
        if (e.NewItems != null) foreach (RoomPlayer p in e.NewItems.OfType<RoomPlayer>().Where(p => !p.IsLocal)) ShadowNoels.Add(p.Id, ProfileOf(p));
        if (someoneLeft && !HasOpponents())
            EndMatch("no opponents are left", Localization.CradleNoelsText.cradlenoels_match_no_opponents);
    }

    /// <summary>Whether anyone is left to fight: someone else in the room, and, in a mode with sides, someone on another side.</summary>
    private static bool HasOpponents()
    {
        var room = session.Room;
        var others = room.Players.Where(p => !p.IsLocal).ToList();
        if (others.Count == 0) return false;
        return room.Settings.MainMode == GameMode.PvE || others.Any(p => ShadowNoels.AreOpponents(room.LocalPlayer.Faction, p.Faction));
    }

    private static void Notify(string text)
    {
        Plugin.Logger.LogInfo(text);
        try { UILog.Instance.AddAlert(text); }
        catch (Exception ex) { Plugin.Logger.LogDebug("Showing a notice: " + ex.Message); }
    }

    /// <summary>Called when the local player's attack lands on a remote player's puppet: that player's own machine decides what the hit does.</summary>
    internal static bool ReportHit(int target, int hp, int mp)
    {
        if (session == null || (hp <= 0 && mp <= 0)) return false;
        float now = Time.unscaledTime;
        if (lastHitSent.TryGetValue(target, out float last) && now - last < HitInterval) return false;
        lastHitSent[target] = now;
        session.SendHit(target, hp, mp);
        return true;
    }

    private static void OnHit(int from, int hp, int mp) => incomingHits.Enqueue((from, hp, mp));

    private static void ApplyHits(PRNoel local)
    {
        while (incomingHits.Count > 0)
        {
            var (from, hp, mp) = incomingHits.Dequeue();
            var attack = new NelAttackInfo
            {
                attr = MGATTR.NORMAL,
                ndmg = NDMG.DEFAULT,
                hpdmg0 = hp,
                mpdmg0 = mp,
                fix_damage = true,
                parryable = false,
                shield_break_ratio = 1f,
                ignore_nodamage_time = true,
                nodamage_time = 20
            };
            local.DMG.applyDamage(attack, true);
        }
    }

    private static void OnBegin(int countdown, int round) => pendingBegin = (countdown, round);

    [CLCommand("aaaa.cradlenoels.match", Description = "Show the state of the running match: phase, the player's place, the area and every remote player.")]
    private static string StatusCommand()
    {
        if (session == null) return "No match is running.";
        var text = new StringBuilder();
        var local = ShadowNoels.LocalPlayer;
        text.AppendLine($"phase {phase}, {(session.Room.IsHost ? "host" : "client")}, connection {session.End}, world started {worldStarted}, placed {placed}, reported loaded {reported}");
        text.AppendLine($"battlefield {field?.MapKey ?? "none"}, area {(arena == null ? "none" : arena.Current.ToString())}");
        if (local != null && local.Mp != null)
        {
            local.getPosition(out float x, out float y);
            text.AppendLine($"you: map {local.Mp.key} at {x:0.0},{y:0.0}");
        }
        else text.AppendLine("you: no player in a map");
        text.AppendLine($"shadow noels active {ShadowNoels.Active}, remote players {ShadowNoels.Instances.Count}");
        foreach (var instance in ShadowNoels.Instances.Values)
        {
            var s = instance.Snapshot;
            text.AppendLine($"  #{instance.ID} {instance.Profile.Nickname}: " + (s == null ? "no state received"
                : $"map {s.MapKey} at {s.X:0.0},{s.Y:0.0}") + (instance.Noel != null ? ", standing in your map" : ", not in your map"));
        }
        return text.ToString().TrimEnd();
    }

    internal static void Tick()
    {
        if (pendingExit != null)
        {
            string notice = pendingExit;
            pendingExit = null;
            ExitToTitle(notice);
            return;
        }
        if (session == null) return;
        session.Poll();
        if (session.End != RoomEnd.None)
        {
            EndMatch("the room connection ended: " + session.End, session.End == RoomEnd.Closed
                ? Localization.CradleNoelsText.cradlenoels_match_host_closed : Localization.CradleNoelsText.cradlenoels_match_connection_lost);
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
        if (phase == Phase.Fight) ApplyHits(local);
        else incomingHits.Clear();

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

        if (arena != null)
        {
            arena.Bind(local.Mp);
            arena.Tick(local, Time.unscaledDeltaTime);
        }
        SendPose(local);
        Advance();
    }

    private static void Place(PRNoel local)
    {
        var room = session.Room;
        var plan = SpawnPlan.For(field, room.Settings, room.Players.ToList(), room.LocalPlayer.Id, local.Mp);
        Vector2 spawn;
        if (plan.HasValue)
        {
            spawn = plan.Value;
            local.setTo(spawn.x, spawn.y);
            local.Phy?.killSpeedForce(true, true, true, true, true);
        }
        else
        {
            // No floor in the battlefield: stay where the game put the player rather than guess a place that may be outside the map.
            local.getPosition(out float x, out float y);
            spawn = new Vector2(x, y);
            Plugin.Logger.LogWarning($"No floor found in the battlefield {field.MapKey}; the player stays at {x:0.0},{y:0.0}.");
        }
        arena.Enclose(spawn);
        placed = true;
        framesSincePlaced = 0;
        Plugin.Logger.LogInfo($"Placed at {spawn.x:0.0},{spawn.y:0.0} in {local.Mp.key}; area {arena.Current}.");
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
                    Plugin.Logger.LogInfo("Reported the world loaded.");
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
                    CloseTimer();
                    Plugin.Logger.LogInfo("The fight begins.");
                }
                break;
        }
    }

    private static void StartCountdown(int countdown, int round)
    {
        pendingBegin = null;
        phase = Phase.Countdown;
        Plugin.Logger.LogInfo($"Countdown {countdown} s, round {round} s.");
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
