using System;
using System.Linq;
using nel;
using m2d;
using UnityEngine;
using CradleLoader.UI;
using CradleNoels.Localization;

namespace CradleNoels.Battle;

internal sealed class PvpRound : IDisposable
{
    private readonly RoomSession room;
    private readonly MatchReferee referee = new();
    private readonly System.Collections.Generic.Dictionary<int, LifeState> lives = new();
    private RescuePrompt prompt;
    private int assigned = -1, assignedTicket;
    private bool reported;
    private int? pendingWinner;
    internal bool AwaitingFinalFrame => pendingWinner.HasValue;
    private readonly bool hasOpposingSides;
    private readonly System.Collections.Generic.Dictionary<int, int> deadlines = new();
    private readonly System.Collections.Generic.HashSet<PR> ghosts = new();
    private Map2d map;
    private M2DrawBinder bars;
    private ShadowNoel watched;
    private ResultOverlay result;
    internal bool Finished { get; private set; }
    internal bool LocalDown => reported || lives.TryGetValue(room.Room.LocalPlayer.Id, out var s) && s != LifeState.Alive;
    internal bool CanAttack(int id) => !Finished && (!lives.TryGetValue(id, out var s) || s == LifeState.Alive);
    internal bool Spectator => lives.TryGetValue(room.Room.LocalPlayer.Id, out var state) && state == LifeState.Out;
    internal bool IsOut(int id) => lives.TryGetValue(id, out var s) && s == LifeState.Out;

    internal PvpRound(RoomSession room)
    {
        this.room = room;
        foreach (var p in room.Room.Players) referee.Fighters[p.Id] = new MatchReferee.Fighter { Id = p.Id, Faction = p.Faction };
        hasOpposingSides = referee.Fighters.Values.Select(f => f.Faction).Distinct().Skip(1).Any();
        referee.Nearby = Nearby;
        referee.Changed = f =>
        {
            if (f.State == LifeState.Alive) room.CurrentScore.Revive(f.Id);
            if (f.State == LifeState.Out) room.RecordElimination(f.Id);
            room.PublishLife(f.Id, f.State, f.Helper, f.Deadline, f.Ticket);
        };
        referee.Finished = winner => room.PublishResult(room.Room.Settings.MainMode == GameMode.PvE ? RoundScore.Failed : winner);
        room.KnockoutReceived += Knockout;
        room.RescueCompleted += Completed;
        room.LifeReceived += Life;
        room.ResultReceived += Finish;
    }

    private void Knockout(int id)
    {
        if (MatchFlow.Fighting) { room.CurrentScore.Down(id, MatchClock.Frame); referee.Down(id, MatchClock.Frame); }
    }

    private void Completed(int helper, int casualty, int ticket)
    {
        if (referee.Complete(helper, casualty, ticket, MatchClock.Frame)) room.RecordRescue(helper, casualty);
    }
    internal void Remove(int id)
    {
        referee.Fighters.Remove(id);
        lives.Remove(id);
        deadlines.Remove(id);
        if (assigned == id) ClearPrompt();
    }

    private bool Position(int id, out Vector2 position)
    {
        if (id == room.Room.LocalPlayer.Id && ShadowNoels.LocalPlayer is PRNoel local)
        {
            position = new Vector2(local.x, local.y);
            return true;
        }
        if (ShadowNoels.Instances.TryGetValue(id, out var instance) && instance.Snapshot is NoelSnapshot s && s.MapKey == ShadowNoels.LocalPlayer?.Mp?.key)
        {
            position = new Vector2(s.X, s.Y);
            return true;
        }
        position = default;
        return false;
    }

    private bool Nearby(int first, int second) => Position(first, out var a) && Position(second, out var b) && (a - b).sqrMagnitude <= 4f;

    internal void Step(PRNoel pr)
    {
        if (Finished || pr == null) return;
        if (pendingWinner is int winner)
        {
            if (MatchClock.Frame >= room.ResultFrame) Finish(winner);
            return;
        }
        if (pr.hp <= 0 && !LocalDown)
        {
            reported = true;
            pr.Skill.killHoldMagic();
            pr.changeState(PR.STATE.DOWN_STUN);
            pr.SpSetPose("down_u");
            room.ReportKnockout();
        }
        if (LocalDown && !Spectator && pr.hp > 0) pr.hp = 0;
        UpdateWorld(pr);
        if (room.Room.IsHost) referee.Step(MatchClock.Frame, hasOpposingSides);
        if (assigned >= 0 && !LocalDown && prompt == null && pr.isNormalState() && !Finished)
        {
            var attempt = new RescuePrompt(this, assigned, assignedTicket);
            if (attempt.Start(pr)) prompt = attempt;
        }
    }

    private void Life(int id, LifeState state, int helper, int deadline, int ticket)
    {
        if (Finished) return;
        bool changed = !lives.TryGetValue(id, out var previous) || previous != state;
        lives[id] = state;
        if (state == LifeState.Down) deadlines[id] = deadline;
        else deadlines.Remove(id);
        if (changed && state == LifeState.Down && room.CurrentScore.Players.TryGetValue(id, out var casualty) &&
            room.Room.Players.Any(p => p.Id != id && p.Faction == casualty.Side && CanAttack(p.Id)))
            room.RecordDown(id);
        if (id == room.Room.LocalPlayer.Id)
        {
            if (state == LifeState.Out && ShadowNoels.LocalPlayer is PRNoel ghost)
            {
                Recover(ghost, ghost.maxhp);
                ghost.changeState(PR.STATE.NORMAL);
                ghost.SpSetPose("stand");
                MakeGhost(ghost);
                UpdateWorld(ghost);
            }
            if (state == LifeState.Alive && reported)
            {
                reported = false;
                var pr = ShadowNoels.LocalPlayer;
                Recover(pr, Math.Min(50, pr.maxhp));
                pr.changeState(PR.STATE.NORMAL);
                pr.SpSetPose("stand");
            }
        }
        if (state == LifeState.Out && ShadowNoels.Instances.TryGetValue(id, out var remote) && remote.Noel != null)
        {
            remote.Noel.hp = remote.Noel.maxhp;
            MakeGhost(remote.Noel);
        }
        if (assigned == id && (helper != room.Room.LocalPlayer.Id || ticket != assignedTicket)) ClearPrompt();
        if (helper == room.Room.LocalPlayer.Id && state == LifeState.Down)
        {
            assigned = id;
            assignedTicket = ticket;
        }
    }

    private static void Recover(PRNoel pr, int hp)
    {
        pr.hp = 0;
        pr.cureHp(hp, false, true);
        pr.Ser.Cure(SER.DEATH);
        pr.resetFlagsForGameOver();
        pr.recheck_emot = true;
    }

    private void MakeGhost(PR pr)
    {
        pr.Anm.getAnimator().alpha = 0.22f;
        if (!ghosts.Add(pr)) return;
        pr.Skill.killHoldMagic();
        pr.Phy?.killSpeedForce(true, true, true, true, true);
        var body = pr.getRigidbody();
        if (body != null) body.simulated = false;
        for (int i = 0; i < pr.Mp.count_movers; i++)
        {
            if (pr.Mp.getMv(i) is NelEnemy enemy && enemy.getAI() is NAI ai && ai.AimPr == pr) ai.AimPr = null;
        }
    }

    private void UpdateWorld(PRNoel local)
    {
        if (map != local.Mp)
        {
            if (bars != null) map?.remED(bars);
            map = local.Mp;
            bars = map.setED("CradleNoelsRescue", DrawBars);
        }
        foreach (var remote in ShadowNoels.Instances.Values)
            if (remote.Noel != null && IsOut(remote.ID)) MakeGhost(remote.Noel);
        if (!Spectator) return;
        MakeGhost(local);
        // Prefer a living teammate; a spectator never becomes the map's playable character.
        ShadowNoel follow = null;
        foreach (var remote in ShadowNoels.Instances.Values)
        {
            if (remote.Noel == null || !CanAttack(remote.ID)) continue;
            follow ??= remote.Noel;
            if (remote.Profile.Faction == room.Room.LocalPlayer.Faction) { follow = remote.Noel; break; }
        }
        if (follow != watched)
        {
            watched = follow;
            local.NM2D.Cam.assignBaseMover(follow != null ? (M2Mover)follow : local);
        }
    }

    private bool DrawBars(XX.EffectItem ef, M2DrawBinder binder)
    {
        foreach (var pair in deadlines)
        {
            PR actor = pair.Key == room.Room.LocalPlayer.Id ? ShadowNoels.LocalPlayer :
                ShadowNoels.Instances.TryGetValue(pair.Key, out var remote) ? remote.Noel : null;
            if (actor == null || actor.destructed || actor.Mp != map) continue;
            ef.x = actor.x; ef.y = actor.mbottom + 0.22f;
            var mesh = ef.GetMesh("", 0xe0281616u, XX.BLEND.NORMAL);
            mesh.Col = XX.C32.d2c(0xe0281616u);
            mesh.Rect(0f, 0f, 54f, 7f);
            float width = 50f * Mathf.Clamp01((pair.Value - MatchClock.Frame) / (10f * MatchClock.Hz));
            mesh.Col = XX.C32.d2c(0xffe44b4bu);
            mesh.Rect(-25f + width * 0.5f, 0f, width, 3f);
        }
        return true;
    }

    private void ClearPrompt()
    {
        assigned = -1;
        var old = prompt;
        prompt = null;
        old?.Cancel();
    }

    private void Finish(int winner)
    {
        if (Finished) return;
        if (!room.Room.IsHost && MatchClock.Running && MatchClock.Frame < room.ResultFrame)
        {
            pendingWinner = winner;
            return;
        }
        pendingWinner = null;
        Finished = true;
        ClearPrompt();
        var pr = ShadowNoels.LocalPlayer;
        if (pr?.NM2D.GM?.isActive() == true) pr.NM2D.GM.deactivate(true);
        result = new ResultOverlay(room);
    }

    public void Dispose()
    {
        room.KnockoutReceived -= Knockout;
        room.RescueCompleted -= Completed;
        room.LifeReceived -= Life;
        room.ResultReceived -= Finish;
        ClearPrompt();
        result?.Dispose();
        if (bars != null) map?.remED(bars);
        if (watched != null && ShadowNoels.LocalPlayer is PRNoel local) local.NM2D.Cam.assignBaseMover(local);
        foreach (var pr in ghosts)
        {
            if (pr == null || pr.destructed) continue;
            pr.Anm.getAnimator().alpha = 1f;
            if (pr.getRigidbody() is Rigidbody2D body) body.simulated = true;
        }
    }

    private sealed class RescuePrompt : IGachaListener
    {
        private readonly PvpRound round;
        private readonly int target, ticket;
        private AbsorbManager absorb;
        internal RescuePrompt(PvpRound round, int target, int ticket) { this.round = round; this.target = target; this.ticket = ticket; }
        public bool individual => true;
        public bool canAbsorbContinue() => round.assigned == target && round.assignedTicket == ticket && !round.Finished && !round.LocalDown;

        internal bool Start(PRNoel pr)
        {
            absorb = pr.getAbsorbContainer().initSpecialGachaNotDiffFix(pr, this, PrGachaItem.TYPE.REP, 6);
            if (absorb == null) return false;
            absorb.kirimomi_release = false;
            pr.Skill.killHoldMagic();
            pr.setStateToEvGacha();
            return true;
        }

        public void absorbFinished(bool abort)
        {
            absorb = null;
            if (!abort && canAbsorbContinue()) round.room.FinishRescue(target, ticket);
            if (abort && round.prompt == this) round.prompt = null;
        }

        internal void Cancel() => absorb?.destruct();
    }
}
