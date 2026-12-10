using System;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using CradleLoader;
using CradleLoader.DevConsole;
using CradleNoels.Network;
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
    private static int weatherMask = -1;
    private static BattleArena arena;
    private static UiMgmTimer timer;
    private static bool worldStarted, placed, reported, warnedEvent, equipped;
    private static int framesInWorld, framesSincePlaced, framesWrongMap;
    private static float nextPose;
    private static NoelSnapshot lastPose;
    private static ulong lastStatusBits;
    private static (int countdown, int round)? pendingBegin;
    private static bool matchWorld;
    private static string pendingExit, titleNotice;
    private static int titleNoticeFrames;
    private static readonly System.Collections.Generic.Queue<(int from, HitInfo hit)> incomingHits = new();
    private static readonly System.Collections.Generic.Queue<(int id, int hp, int mp, int style)> shownDamage = new();
    private static readonly System.Collections.Generic.Queue<(int id, MagicEvent step)> shownMagic = new();
    private static readonly System.Collections.Generic.Dictionary<(int target, NelAttackInfo attack), float> lastHitSent = new();
    private const float HitInterval = 0.2f;
    private const int EquipFrames = 10;

    private static PvpRound round;
    private static int fightAt, endsAt;
    internal static BattleRound CurrentRound { get; private set; }
    internal static bool Active => session != null;
    internal static RoomSession BattleChat => session;
    internal static bool Fighting => phase == Phase.Fight;
    internal static bool PlayerPlaced => Active && placed;
    internal static bool Settled => round?.Finished == true;
    internal static bool LocalDown => round?.LocalDown == true;
    internal static bool CanTarget(int id) => round?.CanAttack(id) == true;
    internal static bool Spectating => round?.Spectator == true;
    internal static bool IsSpectator(PR pr) => pr is ShadowNoel puppet ? round?.IsOut(puppet.ID) == true : Spectating && pr == ShadowNoels.LocalPlayer;
    private static bool transitionRequested;

    private static void RequestTransition()
    {
        transitionRequested = true;
        ResultOverlay.BeginClose();
    }

    private static void Transition()
    {
        var room = session;
        Stop("round completed", keepRoom: true);
        TitleFlow.QueueReturn(room, previousRunInBackground);
        ExitToTitle(null);
    }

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
        transitionRequested = false;
        matchWorld = true;
        incomingHits.Clear();
        shownDamage.Clear();
        shownMagic.Clear();
        MagicWatch.Reset();
        lastHitSent.Clear();
        previousRunInBackground = restoreRunInBackground;
        phase = Phase.Loading;
        worldStarted = placed = reported = warnedEvent = equipped = false;
        framesInWorld = framesSincePlaced = framesWrongMap = 0;
        pendingBegin = null;
        nextPose = 0f;
        lastPose = null;

        var room = session.Room;
        var settings = room.Settings;
        try
        {
            var selected = CurrentRound = settings.PreviewRotation(RoomBattlefield.Load()).RoundAt(session.RoundIndex);
            session.CurrentScore.Map = selected.Map.Name;
            session.CurrentScore.MapKey = selected.Map.MapKey;
            field = selected.Map;
            weatherMask = selected.Weather;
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
        ShadowNoels.AreOpponents = settings.AreOpponents;
        foreach (var player in room.Players.Where(p => !p.IsLocal)) ShadowNoels.Add(player.Id, ProfileOf(player));
        room.Players.CollectionChanged += PlayersChanged;
        session.PoseReceived += ShadowNoels.Receive;
        session.BeginReceived += OnBegin;
        session.ClockReceived += MatchClock.Grant;
        round = new PvpRound(session);
        EnemySync.Bind(session);
        session.RoundTransition += RequestTransition;
        session.HitReceived += OnHit;
        session.DamageReceived += OnDamage;
        session.MagicReceived += OnMagic;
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
    internal static void Stop(string reason, bool keepRoom = false)
    {
        if (session == null) return;
        Plugin.Logger.LogInfo("Match stopped: " + reason);
        var ending = session;
        session = null;
        phase = Phase.None;
        if (ending.Room != null) ending.Room.Players.CollectionChanged -= PlayersChanged;
        ending.PoseReceived -= ShadowNoels.Receive;
        ending.BeginReceived -= OnBegin;
        ending.ClockReceived -= MatchClock.Grant;
        MatchClock.Stop();
        MapWeather.Clear();
        EnemySync.Clear();
        weatherMask = -1;
        round?.Dispose();
        round = null;
        ending.HitReceived -= OnHit;
        ending.DamageReceived -= OnDamage;
        ending.MagicReceived -= OnMagic;
        ending.RoundTransition -= RequestTransition;
        if (!keepRoom) ending.Dispose();
        CurrentRound = null;
        CloseTimer();
        arena?.Unbind();
        arena = null;
        field = null;
        ShadowNoels.Clear();
        ShadowNoels.Active = false;
        ShadowNoels.ShowFactions = false;
        if (!keepRoom) UnityEngine.Application.runInBackground = previousRunInBackground;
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
                EnemySync.Forget(p.Id);
                round?.Remove(p.Id);
                ShadowNoels.Remove(p.Id);
                if (p.IsLocal) continue;
                someoneLeft = true;
            }
        }
        if (e.NewItems != null) foreach (RoomPlayer p in e.NewItems.OfType<RoomPlayer>().Where(p => !p.IsLocal)) ShadowNoels.Add(p.Id, ProfileOf(p));
        if (someoneLeft && !session.HostLeftAlone && !Settled && !(Fighting && round != null) && !HasOpponents())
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

    internal static void Notify(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (session != null) { session.AddNotice(text); return; }
        try { UILog.Instance.AddAlert(text); }
        catch (Exception ex) { Plugin.Logger.LogDebug("Showing a notice: " + ex.Message); }
    }

    /// <summary>Called when the local player's attack lands on a remote player's puppet: that player's own machine decides what the hit does.</summary>
    internal static bool ReportHit(int target, NelAttackInfo attack, HitInfo hit)
    {
        if (session == null || !Fighting || Settled || LocalDown || round?.CanAttack(target) == false ||
            (hit.Hp <= 0 && hit.Mp <= 0 && hit.StatusDamage?.Length is not > 0)) return false;
        // One attack can touch a puppet on many frames in a row; separate attacks, like each water shard, all count.
        float now = MatchClock.Frame / (float)MatchClock.Hz;
        if (lastHitSent.TryGetValue((target, attack), out float last) && now - last < HitInterval) return false;
        lastHitSent[(target, attack)] = now;
        session.SendHit(target, hit);
        return true;
    }

    /// <summary>Reads a landed attack while the game has it aimed at this victim: its throw direction and strength are only set then.</summary>
    internal static HitInfo DescribeHit(NelAttackInfo attack, M2Mover attacker, M2Mover victim)
    {
        float push = 0f;
        if (attack.knockback_len > 0f && attack.knockback_ratio_t > 0f)
        {
            float side = attack.burst_vx != 0f ? Math.Sign(attack.burst_vx) : victim.x >= attacker.x ? 1f : -1f;
            // The game splits a push between both sides by weight, and two players weigh the same.
            float share = attack.knockback_ratio_p <= 0f ? 1f : attack.knockback_ratio_t / (attack.knockback_ratio_p + attack.knockback_ratio_t);
            push = side * attack.knockback_len * share;
        }
        return new HitInfo
        {
            Hp = attack._hpdmg, Mp = attack._mpdmg, Attribute = attack.attr, DamageType = attack.ndmg,
            ShieldRatio = attack.shield_break_ratio, Parryable = attack.parryable, IgnoreInvincibility = attack.ignore_nodamage_time,
            InvincibilityFrames = attack.nodamage_time, StatusDamage = attack.SerDmg?.OItem.ToArray(),
            BurstX = attack.burst_vx, BurstY = attack.burst_vy,
            Huttobi = attack.huttobi_ratio, HuttobiThresh = attack._burst_huttobi_thresh,
            Push = push, X = attack.hit_x, Y = attack.hit_y
        };
    }

    internal static void ReceiveEnemyHit(HitInfo hit) => incomingHits.Enqueue((-1, hit));
    private static void OnHit(int from, HitInfo hit) => incomingHits.Enqueue((from, hit));

    private static void OnDamage(int id, int hp, int mp, int style) => shownDamage.Enqueue((id, hp, mp, style));

    private static void OnMagic(int id, MagicEvent step) => shownMagic.Enqueue((id, step));

    /// <summary>A number popped up on the local player; the others show it on the puppet.</summary>
    internal static void ReportDamage(int hp, int mp, M2DmgCounterItem.DC style)
    {
        if (session == null || !placed || (hp == 0 && mp == 0 && style != M2DmgCounterItem.DC.GUARD)) return;
        session.SendDamage(hp, mp, (int)style);
    }

    private static ShadowNoel PuppetOf(int id) =>
        ShadowNoels.Instances.TryGetValue(id, out var other) && other.Noel != null && !other.Noel.destructed ? other.Noel : null;

    // Repeats on the puppets what the other players reported. A player who is not in this map has no puppet, and nothing to show.
    private static void ReplayOthers()
    {
        while (shownDamage.Count > 0)
        {
            var (id, hp, mp, style) = shownDamage.Dequeue();
            PuppetOf(id)?.ShowHit(hp, mp, (M2DmgCounterItem.DC)style);
        }
        int waiting = shownMagic.Count;
        while (waiting-- > 0)
        {
            var (id, step) = shownMagic.Dequeue();
            var puppet = PuppetOf(id);
            if (puppet == null || step.Tick > MatchClock.Frame)
            {
                if (ShadowNoels.Instances.ContainsKey(id)) shownMagic.Enqueue((id, step));
                continue;
            }
            try { MagicReplay.Apply(puppet, step); }
            catch (Exception ex) { Plugin.Logger.LogWarning($"Repeating the magic of player {id} ({step}): {ex}"); }
        }
    }

    private static void ApplyHits(PRNoel local)
    {
        while (incomingHits.Count > 0)
        {
            var (from, hit) = incomingHits.Dequeue();
            if (LocalDown || local.hp <= 0 || Settled) continue;
            var attack = hit.Attack();
            int before = local.hp;
            local.DMG.applyDamage(attack, true);
            if (from >= 0 && local.hp < before) session.AppliedHit(from, local.hp <= 0);
            // A push is separate from the damage: the game adds it right after, unless the damage code declined it.
            if (hit.Push != 0f && attack._apply_knockback_current && local.canApplyKnockBack())
                local.addKnockbackVelocity(hit.Push / 22f * 1.35f, attack, local);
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
        if (session == null) return;
        if (session.HostLeftAlone)
        {
            Stop("last guest left");
            ExitToTitle(null);
            return;
        }
        if (transitionRequested)
        {
            if (ResultOverlay.CloseComplete) Transition();
            return;
        }
        if (session.End != RoomEnd.None && round?.AwaitingFinalFrame != true)
        {
            EndMatch("the room connection ended: " + session.End, session.End == RoomEnd.Closed
                ? Localization.CradleNoelsText.cradlenoels_match_host_closed : Localization.CradleNoelsText.cradlenoels_match_connection_lost);
            return;
        }

        if (Settled) return;
        var local = ShadowNoels.LocalPlayer;
        if (local == null || local.destructed || local.Mp == null)
        {
            placed = false;
            framesInWorld = 0;
            return;
        }
        framesInWorld++;
        if (!Fighting) incomingHits.Clear();
        ReplayOthers();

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
        if (field != null) MapWeather.Apply(local.NM2D.NightCon, weatherMask);

        if (!placed && arena != null)
        {
            if (!local.Mp.point_prepared || local.Mp.need_init_action || local.Mp.need_reentry_flag) return;
            Place(local);
            if (!placed) return;
        }
        else if (!placed) placed = true;
        framesSincePlaced++;
        if (!equipped && placed && framesSincePlaced >= EquipFrames)
        {
            equipped = true;
            MatchLoadout.Apply(session.Room.Settings, local);
        }

        if (arena != null)
        {
            arena.Bind(local.Mp);
            if (!MatchClock.Running) arena.Tick(local, Time.unscaledDeltaTime);
        }
        if (!MatchClock.Running)
        {
            SendPose(local);
            MagicWatch.Poll(local);
        }
        while (MagicWatch.TryTake(out var step)) session.SendMagic(step);
        Advance();
    }

    internal static void AfterWorldFrame()
    {
        var local = ShadowNoels.LocalPlayer;
        if (local == null || Settled) return;
        MagicWatch.Poll(local);
        SendPose(local);
        if (!LocalDown) WormWalls.Tick();
        arena?.Tick(local, 1f / MatchClock.Hz);
        if (phase == Phase.Countdown) Advance();
        if (!Fighting) return;
        EnemySync.Tick(local);
        ApplyHits(local);
        round?.Step(local);
        if (session.Room.IsHost && MatchClock.Frame >= endsAt && !session.Sealed)
            session.PublishResult(RoundScore.TimedOut);
    }

    private static void Place(PRNoel local)
    {
        var room = session.Room;
        var plan = SpawnPlan.For(field, room.Settings, room.Players.ToList(), room.LocalPlayer.Id, local.Mp, out int excluded);
        Vector2 spawn;
        if (plan.HasValue)
        {
            spawn = plan.Value.Position;
            arena.Enclose(plan.Value.Area);
            local.setTo(spawn.x, spawn.y);
            local.Phy?.killSpeedForce(true, true, true, true, true);
        }
        else
        {
            local.getPosition(out float x, out float y);
            spawn = new Vector2(x, y);
            var standing = new Vector2(x, local.mbottom - SpawnPlan.StandingOffset);
            if (excluded > 0 || SpawnPlan.NearWorm(standing, WormWalls.BoundsOn(local.Mp)))
            {
                session.LogRoom($"No safe ground on map {field.MapKey}. Excluded {excluded} spawn candidates near worm walls.");
                EndMatch("no safe spawn away from worm walls", Localization.CradleNoelsText.cradlenoels_no_safe_spawn);
                return;
            }
            // A map without a detected floor may still have a safe native entry point.
            Plugin.Logger.LogWarning($"No floor found in the battlefield {field.MapKey}; the player stays at {x:0.0},{y:0.0}.");
        }
        placed = true;
        framesSincePlaced = 0;
        session.LogRoom($"Map {local.Mp.key}: spawn ({spawn.x:0.0},{spawn.y:0.0}), staging area {arena.Current}, spawn candidates excluded near worm walls: {excluded}.");
    }

    private static void SendPose(PRNoel local)
    {
        if (!MatchClock.Running)
        {
            if (Time.unscaledTime < nextPose) return;
            nextPose = Time.unscaledTime + PoseInterval;
        }
        ulong statusBits = local.Ser.get_bits();
        if (MatchClock.Running && MatchClock.Frame % 3 != 0 && lastPose != null &&
            lastPose.State == (int)local.state && lastPose.Pose == local.Anm.pose_title && lastPose.AnimationFrame == local.Anm.cframe &&
            lastPose.ShieldState == (int)local.Skill.ShE.Shield.stt && lastPose.ChantCompleted == local.Skill.magic_chant_completed && lastStatusBits == statusBits) return;
        var snapshot = NoelSnapshot.Capture(local);
        if (snapshot == null) return;
        session.SendPose(snapshot);
        lastPose = snapshot;
        lastStatusBits = statusBits;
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
                if (MatchClock.Frame >= fightAt)
                {
                    phase = Phase.Fight;
                    arena?.Expand();
                    EnemySync.OpenEncounter(ShadowNoels.LocalPlayer);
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
        fightAt = countdown * MatchClock.Hz;
        endsAt = fightAt + round * MatchClock.Hz;
        MatchClock.Start(session);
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
        }
    }
}
