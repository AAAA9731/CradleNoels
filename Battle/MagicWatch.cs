using System.Collections.Generic;
using System.Linq;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

internal static class MagicWatch
{
    private static readonly Queue<MagicEvent> outbox = new();
    private static readonly Dictionary<int, MGKIND> tracked = new();
    private static readonly HashSet<int> seen = new();
    private static readonly List<int> gone = new();
    private static readonly Dictionary<int, Dictionary<string, float>> variables = new();
    private static float nextSample;

    internal static void Reset()
    {
        outbox.Clear(); tracked.Clear(); variables.Clear(); PlayerParticles.Reset(); nextSample = 0f;
    }

    internal static bool TryTake(out MagicEvent step) => outbox.TryDequeue(out step);
    internal static void Queue(MagicEvent step) => outbox.Enqueue(step);

    internal static bool Owned(MagicItem mg)
    {
        if (!MatchFlow.Active || !ShadowNoels.Active || !MagicEvent.Supported(mg.kind)) return false;
        var owner = mg.Caster is M2ShieldHitable shield ? shield.Sld.Mv : mg.Caster as m2d.M2Mover;
        return owner != null && owner == ShadowNoels.LocalPlayer;
    }

    internal static MagicEvent Capture(MagicItem mg, MagicAction action)
    {
        var step = new MagicEvent
        {
            Action = action, Kind = mg.kind, Serial = mg.id, Tick = MatchClock.Frame, Phase = mg.phase, T = mg.t,
            Flags = mg.flags, HitFlags = (int)mg.hittype, CastTime = mg.casttime,
            X = mg.sx, Y = mg.sy, Z = mg.sz, Angle = mg.sa, ToX = mg.dx, ToY = mg.dy, ToZ = mg.dz, ToAngle = mg.da,
            CenterX = mg.Cen.x, CenterY = mg.Cen.y, Aim = mg.aim_agR, Radius = mg.circle_radius,
            AimX = mg.PosA.x, AimY = mg.PosA.y, TargetX = mg.PosT.x, TargetY = mg.PosT.y,
            Boost = mg.Other is MgFireBall.FireBallAssist fire ? fire.boost_level : 0f,
            CircleVisible = mg.DrInj != null && mg.isPreparingCircle, DrawSeed = mg.Ed?.f0 ?? 0, DrawAge = mg.Ed?.t ?? 0f
        };
        if (mg.Mn?.Count > 0)
        {
            step.Shapes = new MagicShape[mg.Mn.Count];
            for (int i = 0; i < step.Shapes.Length; i++) step.Shapes[i] = new MagicShape(mg.Mn.GetHit(i));
        }
        if (mg.Other is MgBlackHole.BHAssist { RayExpectation: { } ray } && mg.phase < 20)
        {
            step.Prediction = true;
            var point = ray.getMapPos();
            step.PredictionX = point.x; step.PredictionY = point.y; step.PredictionAngle = ray.getAngleR();
        }
        if (mg.Other is MgWaterShard.ShardFamily family && mg.phase >= 100 && mg.phase < 2000)
        {
            family.getShardDrawer(mg.phase % 100, out var shard, out var trace, out _, out _);
            if (shard != null) step.ShardSeed = shard.ran0;
            if (trace != null) step.Trail = trace.Select(t => new Vector4(t.x, t.y, t.z, mg.Mp.floort - t.w)).ToArray();
        }
        return step;
    }

    internal static void Observe(MagicItem mg, bool force)
    {
        if (!force && tracked.ContainsKey(mg.id)) return;
        tracked[mg.id] = mg.kind;
        outbox.Enqueue(Capture(mg, MagicAction.Frame));
    }

    internal static void End(MagicItem mg)
    {
        variables.Remove(mg.id);
        if (tracked.Remove(mg.id)) outbox.Enqueue(new MagicEvent { Action = MagicAction.End, Serial = mg.id, Kind = mg.kind, Tick = MatchClock.Frame });
    }

    internal static void Variable(MagicItem mg, string name, double value)
    {
        if (!Owned(mg) || name == null || name.Length > 48 || !float.IsFinite((float)value)) return;
        if (!variables.TryGetValue(mg.id, out var values)) variables[mg.id] = values = new Dictionary<string, float>();
        if (values.Count < 32 || values.ContainsKey(name)) values[name] = (float)value;
    }

    internal static void Particle(MagicItem mg, MagicAction action, string key = null, PTCThread.StFollow follow = default, bool detached = false)
    {
        if (!Owned(mg)) return;
        if (action != MagicAction.ClearParticles && !MagicParticles.Allowed.Contains(key))
        {
            if (action == MagicAction.Particle) variables.Remove(mg.id);
            return;
        }
        var e = Capture(mg, action);
        e.Effect = key; e.Follow = (int)follow; e.Detached = detached;
        if (action == MagicAction.Particle && variables.TryGetValue(mg.id, out var values))
        {
            e.Variables = values.ToArray();
            variables.Remove(mg.id);
        }
        tracked[mg.id] = mg.kind;
        outbox.Enqueue(e);
    }

    internal static void Poll(PRNoel local)
    {
        if (MatchClock.Running)
        {
            if ((MatchClock.Frame & 1) != 0) return;
        }
        else
        {
            if (Time.unscaledTime < nextSample) return;
            nextSample = Time.unscaledTime + 1f / 30f;
        }
        seen.Clear();
        local.NM2D.MGC.countMg((mg, _) =>
        {
            if (!mg.killed && Owned(mg))
            {
                tracked[mg.id] = mg.kind;
                seen.Add(mg.id);
                outbox.Enqueue(Capture(mg, MagicAction.Frame));
            }
            return false;
        }, local);
        gone.Clear();
        foreach (var pair in tracked) if (!seen.Contains(pair.Key)) gone.Add(pair.Key);
        foreach (int id in gone)
        {
            outbox.Enqueue(new MagicEvent { Action = MagicAction.End, Kind = tracked[id], Serial = id, Tick = MatchClock.Frame });
            tracked.Remove(id); variables.Remove(id);
        }
    }
}
