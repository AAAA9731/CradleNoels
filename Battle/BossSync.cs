using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LiteNetLib.Utils;
using m2d;
using nel;
using XX;

namespace CradleNoels.Battle;

// A Boss round runs the game's own Boss on every machine, and only the host decides what it does. Each frame the host
// sends its decisions (tickets, mode changes, reactions to damage) and what the moves read (target, random seed, health);
// a guest's Boss decides nothing itself and runs the native code with those.
internal static class BossSync
{
    private sealed class Part
    {
        // Each part draws from its own stream, seeded alike everywhere, so a move picks the same variant.
        internal readonly XorsMaker Random = new(1u);
        internal readonly List<BossEvent> Outgoing = new();
        internal uint Seed, Ran;
        internal M2Attackable Target;
        internal float TargetX, TargetY;
        internal int Drift;
        internal bool Appeared;
        // Sent in every frame, so a guest that could not use one still gets the body from a later one.
        internal BossEvent? Appear;
    }

    private static readonly Dictionary<NelEnemy, Part> parts = new();
    private static readonly List<NaTicket> added = new();
    private static readonly Random seeds = new();
    // What only the host draws (deciding, taking damage, spawning followers) must not move a part's own stream.
    private static readonly XorsMaker hostOnly = new((uint)seeds.Next(1, int.MaxValue));
    // Calls under way that a guest makes too.
    private static int replayed;
    private static NelEnemy deciding, damaged;
    private static int deciderLook, damagedLook;
    // Inside one of the reactions sent as its own event, what the native code does next is not sent again.
    private static bool reacting;
    // What the host's last call for followers returned; 1 means none came.
    private static int followers = 1;

    private static Part For(NelEnemy e)
    {
        if (!parts.TryGetValue(e, out var part)) parts.Add(e, part = new Part());
        return part;
    }

    internal static bool IsPart(NelEnemy e) => EnemySync.BossRound && e != null && BossBattle.IsBossPart(e) &&
        (EnemySync.IsOwner(e) || EnemySync.IsReplica(e));
    private static bool IsHostPart(NelEnemy e) => EnemySync.IsHost && IsPart(e);
    internal static bool IsGuestPart(NelEnemy e) => !EnemySync.IsHost && IsPart(e);

    // A guest's Boss runs once the host's has appeared: before that its body does not exist.
    internal static bool IsRunning(NelEnemy e) => IsGuestPart(e) &&
        (e is NelEnemyNested nested ? nested.Parent is NelEnemy root && HasAppeared(root) : HasAppeared(e));
    private static bool HasAppeared(NelEnemy e) => parts.TryGetValue(e, out var part) && part.Appeared;

    internal static void Forget(NelEnemy e) => parts.Remove(e);

    internal static void Clear()
    {
        parts.Clear(); added.Clear();
        deciding = damaged = null;
        reacting = false;
        replayed = 0;
        followers = 1;
    }

    internal static XorsMaker Enter(NelEnemy e)
    {
        if (!IsPart(e)) return null;
        var previous = X.Xors;
        X.Xors = For(e).Random;
        return previous;
    }

    internal static void Leave(XorsMaker previous)
    {
        if (previous != null) X.Xors = previous;
    }

    private static XorsMaker Swap(XorsMaker next)
    {
        var previous = X.Xors;
        X.Xors = next;
        return previous;
    }

    internal static XorsMaker Aside() => Swap(hostOnly);

    // A call the guest repeats, made by the host: both run it on the part's stream from the seed just recorded.
    private static XorsMaker Replay(NelEnemy e)
    {
        replayed++;
        return Swap(For(e).Random);
    }

    internal static void EndReplay(XorsMaker previous)
    {
        if (previous == null) return;
        replayed--;
        X.Xors = previous;
    }

    private static void Seed(Part part, uint seed) => part.Random.init(false, seed);
    private static bool Unstarted(NaTicket tk) => tk.prog is PROG.PREPARE or PROG.PREPARE_RECREATED;

    private static int Look(NelEnemy e) => e is NelNBoss_Nusi nusi ? (int)nusi.ma_flower :
        e is NelNBossSpider spider ? (int)spider.AnmSp.cur_anm : 0;

    // Magic that is part of the Boss itself runs natively on a guest; its other projectiles are the host's, replayed.
    // The spider's web and beam are made once and held by the Boss, whose moves stop short without them.
    internal static bool GuestRuns(NelEnemy caster, MGKIND kind) =>
        kind is MGKIND.TACKLE or MGKIND.ENEMYSINK_TO_PR || HeldMagic(caster, kind);

    internal static bool HeldMagic(NelEnemy caster, MGKIND kind) =>
        caster is NelNBossSpider && kind is MGKIND.EF_SPIDERWEB or MGKIND.GENERAL_BEAM && IsPart(caster);

    // ---- Host: what gets decided ----

    private static void Record(NelEnemy e, BossEventKind kind, params float[] values)
    {
        var part = For(e);
        var ev = new BossEvent { Kind = kind, Seed = (uint)seeds.Next(1, int.MaxValue), Ran = e.getAI()?.ran_tk ?? 0, Values = values };
        // One place is left for the appearance.
        if (part.Outgoing.Count == BossData.MaxEvents - 1) part.Outgoing.RemoveAt(0);
        part.Outgoing.Add(ev);
        if (kind == BossEventKind.Ticket)
        {
            part.Seed = ev.Seed;
            part.Ran = ev.Ran;
        }
        // These run native code at once on both sides, so both start it from the same seed.
        else if (RunsAtOnce(kind) || kind == BossEventKind.Shake) Seed(part, ev.Seed);
    }

    private static bool RunsAtOnce(BossEventKind kind) => kind is BossEventKind.State or BossEventKind.SwitchMode or
        BossEventKind.FaintStun or BossEventKind.BurstStun or BossEventKind.Counter;

    internal static bool OpenDecision(NelEnemy e, out XorsMaker previous)
    {
        previous = null;
        if (!IsHostPart(e) || deciding != null) return false;
        deciding = e;
        deciderLook = Look(e);
        added.Clear();
        previous = Aside();
        return true;
    }

    internal static void TicketAdded(NelEnemy e, NaTicket tk)
    {
        if (deciding == e && deciding != null && tk != null && Unstarted(tk) && !added.Contains(tk)) added.Add(tk);
    }

    internal static void CloseDecision(XorsMaker previous)
    {
        Leave(previous);
        var e = deciding;
        deciding = null;
        if (e == null) return;
        // Read the tickets only now: the destination is set after the ticket is added. One decision is one event.
        var tickets = added.Where(Unstarted).Take(BossData.MaxTickets).ToList();
        added.Clear();
        if (tickets.Count > 0)
        {
            // Whether the next one to run is new: then nothing older is left running.
            var values = new List<float> { tickets.Contains(e.getAI().getCurTicket()) ? 1f : 0f };
            foreach (var tk in tickets)
                values.AddRange(new[] { (float)(int)tk.type, tk.priority, tk.aim, tk.depx, tk.depy });
            Record(e, BossEventKind.Ticket, values.ToArray());
        }
        if (Look(e) != deciderLook)
            Record(e, e is NelNBossSpider ? BossEventKind.Pose : BossEventKind.Flower, Look(e));
    }

    internal static bool OpenDamage(NelEnemy e, out XorsMaker previous)
    {
        previous = null;
        if (!IsHostPart(e) || damaged != null) return false;
        damaged = e;
        damagedLook = Look(e);
        previous = Aside();
        return true;
    }

    internal static void CloseDamage(XorsMaker previous)
    {
        Leave(previous);
        var e = damaged;
        damaged = null;
        if (e is NelNBoss_Nusi && Look(e) != damagedLook) Record(e, BossEventKind.Flower, Look(e));
    }

    internal static XorsMaker StateChanging(NelEnemy e, NelEnemy.STATE next)
    {
        if (reacting || next is not (NelEnemy.STATE.DAMAGE or NelEnemy.STATE.DAMAGE_HUTTOBI or NelEnemy.STATE.STUN or NelEnemy.STATE.DIE) ||
            next == e.state || !IsHostPart(e)) return null;
        var sent = For(e).Outgoing;
        // An override and the base method both pass here.
        if (sent.Count > 0 && sent[sent.Count - 1].Kind == BossEventKind.State && (int)sent[sent.Count - 1].Values[0] == (int)next) return null;
        Record(e, BossEventKind.State, (int)next);
        return Replay(e);
    }

    internal static bool OpenReaction(NelEnemy e, BossEventKind kind, out XorsMaker previous)
    {
        previous = null;
        if (reacting || !IsHostPart(e)) return false;
        Record(e, kind);
        previous = Replay(e);
        reacting = true;
        return true;
    }

    internal static void CloseReaction(XorsMaker previous)
    {
        reacting = false;
        EndReplay(previous);
    }

    internal static XorsMaker ModeSwitching(NelNBossSpider spider, int mode, bool jump)
    {
        // Switches made by moves and state changes happen on the guest by themselves.
        if (reacting || replayed > 0 || deciding != spider && damaged != spider || !IsHostPart(spider)) return null;
        Record(spider, BossEventKind.SwitchMode, mode, jump ? 1f : 0f);
        return Replay(spider);
    }

    internal static XorsMaker Shaking(NelNBossSpider spider, float level, float speed)
    {
        if (deciding != spider) return null;
        Record(spider, BossEventKind.Shake, level, speed);
        return Replay(spider);
    }

    internal static void FollowersCalled(int result)
    {
        var root = parts.Keys.FirstOrDefault(e => e is NelEnemyBoss && IsHostPart(e));
        if (root != null) Record(root, BossEventKind.Followers, result);
    }

    internal static int TakeFollowers()
    {
        int result = followers;
        followers = 1;
        return result;
    }

    internal static void Appeared(NelEnemy e)
    {
        if (!IsHostPart(e)) return;
        // A guest's Boss is not spawned by the summoner, so it gets what spawning would have set.
        if (e is NelNBoss_Nusi n)
            Record(e, BossEventKind.Appear, e.x, e.y, (int)e.aim, n.danger_lv, n.time_p1_delay_reduce_ratio, n.time_p1_lock_prob,
                n.time_p2_lock_ratio, n.time_p2_reduce_base_time, n.time_p2_tentacle_afterdelay_ratio,
                n.act3_canmove_alloc_ratio, n.follower_spl_id, n.aiphase2_lock_max, n.FirstPos.x, n.FirstPos.y);
        else Record(e, BossEventKind.Appear, e.x, e.y, (int)e.aim);
        var part = For(e);
        part.Appear = part.Outgoing[part.Outgoing.Count - 1];
        part.Outgoing.RemoveAt(part.Outgoing.Count - 1);
    }

    internal static void Capture(EnemyFrame frame, NelEnemy e)
    {
        if (e is NelEnemyNested nested && nested.Parent is NelNBoss_Nusi parent && EnemySync.Serial(parent) is int serial)
        {
            frame.Parent = serial;
            frame.Part = nested is NelNNusiTentacle tentacle ? (byte)(tentacle.v_id + 1) : (byte)0;
        }
        var part = For(e);
        var ai = e.getAI();
        frame.Boss = new BossData { TargetX = ai?.target_x ?? e.x, TargetY = ai?.target_y ?? e.y, Events = part.Outgoing.ToArray() };
        if (part.Appear is { } appear) frame.Boss.Events = frame.Boss.Events.Prepend(appear).ToArray();
        if (e is NelNBoss_Nusi nusi)
        {
            frame.Boss.Guard = nusi.depert_stun_hp;
            frame.Boss.Extra = nusi.aiphase2_lock;
            frame.Boss.Burst = nusi.burst_counter_success;
            frame.Boss.Cage = nusi.EnCage != null ? (int)nusi.EnCage.anmtype : 0;
        }
        else if (e is NelNBossSpider spider) { frame.Boss.Guard = (int)spider.special_atk_flags; frame.Boss.Extra = spider.stun_count; }
        part.Outgoing.Clear();
    }

    // Inside a decision or a reaction to damage, outside the calls a guest repeats: a guest's Boss does not run this code.
    internal static bool OnlyHere => replayed == 0 && (deciding != null || damaged != null);

    // ---- Both sides ----

    internal static void TicketStarting(NelEnemy e, NaTicket tk)
    {
        if (tk != null && Unstarted(tk) && parts.TryGetValue(e, out var part) && part.Seed != 0) Start(e, part);
    }

    private static void Start(NelEnemy e, Part part)
    {
        Seed(part, part.Seed);
        part.Seed = 0;
        if (e.getAI() is NAI ai) ai.ran_tk = part.Ran;
    }

    // ---- Guest: playing the host's frame ----

    internal static M2Attackable HostTarget(NelEnemy e) => IsGuestPart(e) && parts.TryGetValue(e, out var part) ? part.Target : null;

    internal static void FineTarget(NAI ai)
    {
        if (!IsGuestPart(ai.En) || !parts.TryGetValue(ai.En, out var part)) return;
        ai.target_x = part.TargetX;
        ai.target_y = part.TargetY;
    }

    internal static void Apply(EnemyFrame f, NelEnemy e, M2Attackable target)
    {
        var part = For(e);
        var data = f.Boss;
        part.Target = target;
        part.TargetX = data.TargetX;
        part.TargetY = data.TargetY;
        e.maxhp = f.MaxHp; e.maxmp = f.MaxMp; e.hp = f.Hp; e.mp = f.Mp;
        e.nattr = (ENATTR)f.Attribute;
        if (f.Size > 0f && e.enlarge_level != f.Size) e.fineEnlargeScale(f.Size);
        NoelStatus.Apply(e.Ser, f.Status);
        e.Anm.fineMaterialAppearance(e.Ser);
        if (e is NelNBoss_Nusi nusi)
        {
            // Below zero the native update would start the first stun by itself; the host says when.
            nusi.depert_stun_hp = Math.Max(0, data.Guard);
            nusi.aiphase2_lock = data.Extra;
        }
        else if (e is NelNBossSpider spider)
        {
            spider.special_atk_flags = (NelNBossSpider.SP_ATK)data.Guard;
            spider.stun_count = data.Extra;
        }
        if (target != null && e.getAI() is NAI ai)
        {
            ai.AimPr = target;
            FineTarget(ai);
        }
        foreach (var ev in data.Events) Play(e, part, ev);
        if (e is NelNBoss_Nusi root)
        {
            // The host also changes these where a guest's Boss does not look. A closed cage cuts the first stun short
            // and leaves the cage spinning. Set after the events, which can build the cage.
            root.burst_counter_success = data.Burst;
            if (root.EnCage != null) root.EnCage.anmtype = (NelNBoss_Nusi.MA_CAGE)data.Cage;
        }

        bool running = IsRunning(e);
        if (running && target != null && e.getAI() is NAI { is_awaken: false } asleep) asleep.awakeInit(target);
        // The native code moves the parts; this only puts back one that has wandered off.
        if (!running || Math.Abs(e.x - f.X) + Math.Abs(e.y - f.Y) > 0.6f) e.setTo(f.X, f.Y);
        if (!running) return;
        part.Drift = (int)e.state == f.State && (int)e.aim == f.Aim ? 0 : part.Drift + 1;
        if (part.Drift <= 30) return;
        part.Drift = 0;
        if ((int)e.state != f.State) e.changeState((NelEnemy.STATE)f.State);
        if ((int)e.aim != f.Aim) e.setAim((AIM)f.Aim, sprite_force_aim_set: true);
    }

    private static void Play(NelEnemy e, Part part, BossEvent ev)
    {
        var v = ev.Values;
        if (v.Length < ev.Kind switch
            {
                BossEventKind.Ticket => 6,
                BossEventKind.Appear => 3,
                BossEventKind.SwitchMode or BossEventKind.Shake => 2,
                BossEventKind.State or BossEventKind.Flower or BossEventKind.Pose or BossEventKind.Followers => 1,
                _ => 0
            }) return;
        var previous = X.Xors;
        X.Xors = part.Random;
        try
        {
            switch (ev.Kind)
            {
                // A later frame brings it again if the summoner is not attached yet.
                case BossEventKind.Appear when e is NelEnemyBoss { Summoner: not null } && !part.Appeared:
                    Seed(part, ev.Seed);
                    Spawn(e, part, v);
                    break;
                case BossEventKind.Ticket when IsRunning(e):
                    TakeTickets(e, part, ev);
                    break;
                case BossEventKind.State when IsRunning(e):
                    Seed(part, ev.Seed);
                    e.changeState((NelEnemy.STATE)(int)v[0]);
                    break;
                case BossEventKind.FaintStun when e is NelNBoss_Nusi nusi && IsRunning(e):
                    Seed(part, ev.Seed);
                    nusi.initFaintStun();
                    break;
                case BossEventKind.BurstStun when e is NelNBoss_Nusi nusi && IsRunning(e) && nusi.isFaintCounter():
                    Seed(part, ev.Seed);
                    nusi.initBurstStunPhase(null);
                    break;
                case BossEventKind.Counter when e is NelNBoss_Nusi nusi && IsRunning(e):
                    if (nusi.state == NelEnemy.STATE.DAMAGE && nusi.walk_st < 100) nusi.walk_st = 100;
                    break;
                case BossEventKind.Flower when e is NelNBoss_Nusi nusi && IsRunning(e):
                    nusi.ma_flower = (NelNBoss_Nusi.MA_FLW)(int)v[0];
                    if (nusi.ma_flower == NelNBoss_Nusi.MA_FLW.STATIC && nusi.Anm.poseIs("laugh", strict: true)) nusi.Anm.setPose("stand");
                    break;
                case BossEventKind.SwitchMode when e is NelNBossSpider spider && IsRunning(e):
                    Seed(part, ev.Seed);
                    spider.switchMode((NelNBossSpider.MTYPE)(int)v[0], v[1] != 0f);
                    break;
                case BossEventKind.Shake when e is NelNBossSpider spider && IsRunning(e):
                    Seed(part, ev.Seed);
                    spider.bunzeeShake(v[0], v[1]);
                    break;
                case BossEventKind.Pose when e is NelNBossSpider spider && IsRunning(e):
                    spider.AnmSp.SpSetPose((EnemyAnimatorSpineBossSpider.ANM)(int)v[0]);
                    break;
                case BossEventKind.Followers:
                    followers = (int)v[0];
                    break;
            }
        }
        finally { X.Xors = previous; }
    }

    private static void Spawn(NelEnemy e, Part part, float[] v)
    {
        var nusi = e as NelNBoss_Nusi;
        bool full = nusi != null && v.Length >= 14;
        e.setTo(v[0], v[1]);
        e.setAim((AIM)(int)v[2], sprite_force_aim_set: true);
        if (full)
        {
            nusi.danger_lv = v[3];
            nusi.time_p1_delay_reduce_ratio = v[4];
            nusi.time_p1_lock_prob = v[5];
            nusi.time_p2_lock_ratio = v[6];
            nusi.time_p2_reduce_base_time = v[7];
            nusi.time_p2_tentacle_afterdelay_ratio = v[8];
            nusi.act3_canmove_alloc_ratio = v[9];
            nusi.follower_spl_id = (int)v[10];
            nusi.aiphase2_lock_max = (int)v[11];
        }
        e.quitSummonAndAppear();
        if (full) nusi.FirstPos = new UnityEngine.Vector2(v[12], v[13]);
        part.Appeared = true;
    }

    // The host's decision: its tickets in the order it added them, and one seed for the first that starts.
    private static void TakeTickets(NelEnemy e, Part part, BossEvent ev)
    {
        if (e.getAI() is not NAI ai) return;
        var v = ev.Values;
        part.Seed = ev.Seed;
        part.Ran = ev.Ran;
        int first = 1;
        var current = ai.getCurTicket();
        // A move this machine's own native code has just started (the root ordering a tentacle) is the same move.
        if (current != null && current.type == (NAI.TYPE)(int)v[first] && !current.isQuit() && (Unstarted(current) || current.t < 10f))
        {
            if (!Unstarted(current)) Start(e, part);
            first += 5;
        }
        else if (v[0] != 0f) ai.clearTicket(-1, clear_flag: false);
        for (int i = first; i + 4 < v.Length; i += 5)
        {
            var tk = ai.AddTicket((NAI.TYPE)(int)v[i], (int)v[i + 1]);
            tk.aim = (int)v[i + 2];
            tk.depx = v[i + 3];
            tk.depy = v[i + 4];
        }
    }
}

internal enum BossEventKind : byte
{
    Appear, Ticket, State, FaintStun, BurstStun, Counter, Flower, SwitchMode, Shake, Pose, Followers
}

internal struct BossEvent
{
    internal BossEventKind Kind;
    internal uint Seed, Ran;
    internal float[] Values;
}

// What the host's frame carries for one part of the Boss besides the common enemy values.
internal sealed class BossData
{
    internal const int MaxEvents = 64, MaxTickets = 8;
    private const int MaxValues = 1 + MaxTickets * 5;

    internal float TargetX, TargetY;
    internal int Guard, Extra, Burst, Cage;
    internal BossEvent[] Events = [];

    internal void Write(NetDataWriter w)
    {
        w.Put(TargetX); w.Put(TargetY); w.Put(Guard); w.Put(Extra); w.Put(Burst); w.Put(Cage);
        w.Put((byte)Events.Length);
        foreach (var ev in Events)
        {
            w.Put((byte)ev.Kind); w.Put(ev.Seed); w.Put(ev.Ran);
            w.Put((byte)(ev.Values?.Length ?? 0));
            if (ev.Values != null)
                foreach (float value in ev.Values) w.Put(value);
        }
    }

    internal static BossData Read(NetDataReader r)
    {
        var data = new BossData { TargetX = MagicEvent.Value(r), TargetY = MagicEvent.Value(r), Guard = r.GetInt(), Extra = r.GetInt(),
            Burst = r.GetInt(), Cage = r.GetInt() };
        int count = r.GetByte();
        if (count > MaxEvents) throw new InvalidDataException();
        data.Events = new BossEvent[count];
        for (int i = 0; i < count; i++)
        {
            var ev = new BossEvent { Kind = (BossEventKind)r.GetByte(), Seed = r.GetUInt(), Ran = r.GetUInt() };
            int length = r.GetByte();
            if (ev.Kind > BossEventKind.Followers || ev.Seed == 0 || length > MaxValues) throw new InvalidDataException();
            ev.Values = new float[length];
            for (int j = 0; j < length; j++) ev.Values[j] = MagicEvent.Value(r);
            data.Events[i] = ev;
        }
        return data;
    }
}
