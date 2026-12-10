using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LiteNetLib.Utils;
using m2d;
using nel;
using UnityEngine;

namespace CradleNoels.Battle;

internal struct BossShotRay
{
    internal Vector2 Origin, Delta;
    internal float Radius;
    internal int Power, Minimum;
    internal HITTYPE Targets, Weaken;
    internal M2Ray.COHIT Berserk;
    internal bool Registered;

    internal static BossShotRay Capture(M2Ray ray) => new()
    {
        Origin = ray.getMapPos(), Delta = new Vector2(ray.difmapx, ray.difmapy), Radius = ray.radius_map,
        Power = ray.projectile_power, Minimum = ray.cohitable_min_projectile,
        Targets = ray.hittype & HITTYPE.PR_AND_EN,
        Weaken = ray.hittype_to_week_projectile switch
        {
            HITTYPE.NONE => HITTYPE.NONE,
            HITTYPE.BREAK => HITTYPE.BREAK,
            HITTYPE.KILLED => HITTYPE.KILLED,
            _ => HITTYPE.REFLECTED
        },
        Berserk = ray.cohitable_allow_berserk, Registered = ray.cohitable_assigned
    };

    internal bool CanClash(BossShotRay attack)
    {
        if ((!Registered && !attack.Registered) || attack.Weaken == HITTYPE.NONE) return false;
        int strength = Math.Abs(attack.Power);
        return strength >= Math.Abs(Power) || Minimum > 0 && strength >= Minimum;
    }

    internal M2Ray Place(M2Ray ray, Map2d map, M2Mover caster, Vector2 offset)
    {
        ray.Set(map, caster, Radius, Targets).PosMap(Origin.x + offset.x, Origin.y + offset.y).DirXyM(Delta.x, Delta.y);
        ray.projectile_power = Power;
        ray.cohitable_min_projectile = Minimum;
        ray.hittype_to_week_projectile = Weaken;
        ray.cohitable_allow_berserk = Berserk;
        return ray;
    }

    internal void Write(NetDataWriter w)
    {
        w.Put(Origin.x); w.Put(Origin.y); w.Put(Delta.x); w.Put(Delta.y); w.Put(Radius);
        w.Put(Power); w.Put(Minimum); w.Put((byte)Targets); w.Put((int)Weaken); w.Put((byte)Berserk); w.Put(Registered);
    }

    internal static BossShotRay Read(NetDataReader r)
    {
        var ray = new BossShotRay
        {
            Origin = new Vector2(MagicEvent.Value(r), MagicEvent.Value(r)), Delta = new Vector2(MagicEvent.Value(r), MagicEvent.Value(r)),
            Radius = MagicEvent.Value(r), Power = r.GetInt(), Minimum = r.GetInt(),
            Targets = (HITTYPE)r.GetByte(), Weaken = (HITTYPE)r.GetInt(), Berserk = (M2Ray.COHIT)r.GetByte(), Registered = r.GetBool()
        };
        if (ray.Radius is < 0f or > 32f || ray.Delta.sqrMagnitude > 128f * 128f ||
            ray.Power is < -10000 or > 10000 || ray.Minimum is < 0 or > 10000 ||
            (ray.Targets & ~HITTYPE.PR_AND_EN) != 0 || (int)ray.Berserk > 3 ||
            ray.Weaken is not (HITTYPE.NONE or HITTYPE.REFLECTED or HITTYPE.BREAK or HITTYPE.KILLED))
            throw new InvalidDataException();
        return ray;
    }
}

internal static class BossShotClashes
{
    private const int HistoryLength = 48;
    internal const int MaxSamples = 512;
    private static readonly Dictionary<int, Dictionary<int, Track>> tracks = new();
    private static readonly Dictionary<MgBsSpiderTrapShot.Bullet, int> bulletIds = new();
    private static readonly Dictionary<(int shot, int slot), int> lastReport = new();
    private static M2Ray targetProbe, attackProbe;
    private static int nextBullet;

    internal static MagicItem CurrentMagic;
    internal static int CurrentBullet;
    internal static int CurrentCast;
    internal static bool Active => EnemySync.BossRound && MatchFlow.Fighting && MatchClock.Stepping;

    private sealed class Track
    {
        internal readonly Sample[] History = new Sample[HistoryLength];
        internal int LastTick;
        internal int LastAccepted;
        internal (int source, Sample sample, BossShotRay ray)? Pending;
    }

    private struct Sample
    {
        internal int Tick, Phase;
        internal BossShotRay Ray;
    }

    internal static void SpawnBullet(MgBsSpiderTrapShot.Bullet bullet) => bulletIds[bullet] = ++nextBullet;
    internal static int BulletId(MgBsSpiderTrapShot.Bullet bullet) => bulletIds.TryGetValue(bullet, out int id) ? id : 0;

    internal static List<M2Ray> BeforeCast(M2Ray ray)
    {
        if (!Active || !EnemySync.IsHost || CurrentMagic is not { } magic || !ReferenceEquals(magic.Ray, ray) ||
            magic.Caster is not NelEnemy enemy || !EnemySync.IsOwner(enemy) || magic.Ed == null ||
            magic.kind is MGKIND.TACKLE or MGKIND.ENEMYSINK_TO_PR ||
            ray.ACohitableCheck == null || (ray.hittype & (HITTYPE.PR | HITTYPE.EN | HITTYPE.TARGET_CHECKER)) != HITTYPE.PR)
            return null;

        bool barrage = enemy is NelNBossSpider spider && ReferenceEquals(magic, spider.ConMgTrapShot.MgB);
        if (barrage && CurrentBullet == 0) return null;
        int slot = barrage ? CurrentBullet : CurrentCast++;
        int tick = MatchClock.Frame;
        if (!tracks.TryGetValue(magic.id, out var slots)) tracks.Add(magic.id, slots = new());
        if (!slots.TryGetValue(slot, out var track)) slots.Add(slot, track = new());
        var geometry = BossShotRay.Capture(ray);
        track.History[tick % HistoryLength] = new Sample { Tick = tick, Phase = magic.phase, Ray = geometry };
        track.LastTick = tick;

        if (!track.Pending.HasValue) return null;
        var hit = track.Pending.Value;
        track.Pending = null;
        if (magic.phase != hit.sample.Phase || tick - hit.sample.Tick >= HistoryLength ||
            (ray.hittype & HITTYPE._TEMP_REFLECT) != 0 || !geometry.CanClash(hit.ray) ||
            !ShadowNoels.Instances.TryGetValue(hit.source, out var remote) || remote.Noel?.Mp != ray.Mp ||
            !MatchFlow.CanTarget(hit.source))
            return null;

        // A guest observed an earlier point on this same projectile. Carry that contact forward with the projectile.
        var offset = geometry.Origin - hit.sample.Ray.Origin;
        if (offset.sqrMagnitude > 64f) return null;
        var attacker = hit.ray.Place(new M2Ray(null), ray.Mp, remote.Noel, offset);
        var original = ray.ACohitableCheck;
        ray.ACohitableCheck = new List<M2Ray>(original) { attacker };
        return original;
    }

    internal static (int slot, BossShotRay ray)[] Capture(int shot, int phase, int tick)
    {
        if (!tracks.TryGetValue(shot, out var slots)) return null;
        if (tick % 30 == 0)
            foreach (int stale in slots.Where(p => tick - p.Value.LastTick >= HistoryLength).Select(p => p.Key).ToArray())
                slots.Remove(stale);
        int index = tick % HistoryLength;
        return slots.Where(p => p.Value.LastTick == tick && p.Value.History[index].Phase == phase)
            .Take(MaxSamples).Select(p => (p.Key, p.Value.History[index].Ray)).ToArray();
    }

    internal static void CheckLocal(M2Ray ray)
    {
        if (!Active || EnemySync.IsHost || MatchFlow.LocalDown ||
            (ray.hittype & HITTYPE.TARGET_CHECKER) != 0 || ray.hittype_to_week_projectile == HITTYPE.NONE)
            return;
        var player = ShadowNoels.LocalPlayer;
        if (player == null || (ray.Caster != player &&
            !(CurrentMagic?.Caster is M2ShieldHitable shield && shield.Sld.Mv == player && CurrentMagic.Ray == ray)))
            return;
        EnemyShots.CheckClashes(ray, BossShotRay.Capture(ray));
    }

    internal static void Report(EnemyShot shot, M2Ray local, BossShotRay attack, RoomSession room)
    {
        int id = shot.Magic.Serial, tick = shot.Magic.Tick;
        if (MatchClock.Frame - tick > 3) return;
        foreach (var (slot, ray) in shot.ClashRays)
        {
            if (!ray.CanClash(attack) || !MayOverlap(ray, attack) ||
                (lastReport.TryGetValue((id, slot), out int last) && tick - last < 6)) continue;
            var target = ray.Place(targetProbe ??= new M2Ray(null), local.Mp, null, Vector2.zero);
            if (!Opponents(target, local) || !target.checkCohit(local)) continue;
            lastReport[(id, slot)] = tick;
            room.SendBossShotClash(id, slot, tick, attack);
        }
    }

    internal static void Receive(int source, int shot, int slot, int tick, BossShotRay attack)
    {
        if (!MatchFlow.Fighting || !EnemySync.BossRound || !MatchFlow.CanTarget(source) ||
            tick <= 0 || tick > MatchClock.Frame || MatchClock.Frame - tick >= HistoryLength ||
            !tracks.TryGetValue(shot, out var slots) || !slots.TryGetValue(slot, out var track) ||
            tick <= track.LastAccepted || track.Pending.HasValue ||
            !ShadowNoels.Instances.TryGetValue(source, out var remote) || remote.Noel?.Mp is not Map2d map)
            return;
        var sample = track.History[tick % HistoryLength];
        if (sample.Tick != tick || !sample.Ray.CanClash(attack)) return;
        var target = sample.Ray.Place(targetProbe ??= new M2Ray(null), map, null, Vector2.zero);
        var attacker = attack.Place(attackProbe ??= new M2Ray(null), map, remote.Noel, Vector2.zero);
        if (!Opponents(target, attacker) || !target.checkCohit(attacker)) return;
        track.LastAccepted = tick;
        track.Pending = (source, sample, attack);
    }

    private static bool Opponents(M2Ray hazard, M2Ray attack)
    {
        var targets = attack.hittype & HITTYPE.PR_AND_EN;
        return (targets & HITTYPE.EN) != 0 && targets != (hazard.hittype & HITTYPE.PR_AND_EN) || hazard.canCohit(attack);
    }

    private static bool MayOverlap(BossShotRay a, BossShotRay b)
    {
        var difference = a.Origin + a.Delta * 0.5f - b.Origin - b.Delta * 0.5f;
        float padding = a.Radius + b.Radius + 0.03f;
        return Math.Abs(difference.x) <= padding + (Math.Abs(a.Delta.x) + Math.Abs(b.Delta.x)) * 0.5f &&
               Math.Abs(difference.y) <= padding + (Math.Abs(a.Delta.y) + Math.Abs(b.Delta.y)) * 0.5f;
    }

    internal static void Forget(int shot)
    {
        tracks.Remove(shot);
        foreach (var key in lastReport.Keys.Where(k => k.shot == shot).ToArray()) lastReport.Remove(key);
    }

    internal static void Prune(HashSet<int> live)
    {
        foreach (int shot in tracks.Keys.Where(id => !live.Contains(id)).ToArray()) tracks.Remove(shot);
    }

    internal static void Clear()
    {
        tracks.Clear();
        bulletIds.Clear();
        lastReport.Clear();
        targetProbe = attackProbe = null;
        CurrentMagic = null;
        CurrentBullet = CurrentCast = nextBullet = 0;
    }
}
