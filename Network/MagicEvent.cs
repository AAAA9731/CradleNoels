using System;
using System.IO;
using System.Collections.Generic;
using nel;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

internal enum MagicAction : byte { Frame, Particle, StopParticle, ClearParticles, End, ActorParticle, ActorStop }

// The serial identifies one caster-owned object, including subprojectiles and overlapping bombs.
internal struct MagicEvent
{
    internal MagicAction Action;
    internal MGKIND Kind;
    internal int Serial, Tick, Phase, Flags, HitFlags;
    internal float T, CastTime, X, Y, Z, Angle, ToX, ToY, ToZ, ToAngle, CenterX, CenterY, Aim, Boost, Radius;
    internal float AimX, AimY, TargetX, TargetY;
    internal string Effect;
    internal int Follow, DrawSeed;
    internal uint ShardSeed;
    internal MagicShape[] Shapes;
    internal bool Prediction;
    internal float PredictionX, PredictionY, PredictionAngle;
    internal float DrawAge;
    internal bool CircleVisible;
    internal UnityEngine.Vector4[] Trail;
    internal bool Detached;
    internal KeyValuePair<string, float>[] Variables;

    internal static bool Supported(MGKIND kind) => kind >= MGKIND.WHITEARROW && kind <= MGKIND.FLOWERYCIRCLE ||
        kind == MGKIND.ITEMBOMB_NORMAL || kind == MGKIND.ITEMBOMB_LIGHT || kind == MGKIND.ITEMBOMB_MAGIC ||
        kind >= MGKIND.PR_PUNCH && kind <= MGKIND.PR_SHINEBOOSTER || kind == MGKIND.PR_BURST || kind == MGKIND.PR_EVADE_JUMP || kind == MGKIND.BASIC_SHOT;

    internal void Write(NetDataWriter w)
    {
        w.Put((byte)Action); w.Put((int)Kind); w.Put(Serial); w.Put(Tick);
        if (Action == MagicAction.End) return;
        w.Put(Phase); w.Put(Flags); w.Put(HitFlags); w.Put(T); w.Put(CastTime);
        w.Put(DrawSeed); w.Put(DrawAge); w.Put(CircleVisible);
        w.Put((byte)(Shapes?.Length ?? 0));
        if (Shapes != null) foreach (var shape in Shapes) shape.Write(w);
        if (Kind == MGKIND.BLACKHOLE)
        {
            w.Put(Prediction);
            if (Prediction) { w.Put(PredictionX); w.Put(PredictionY); w.Put(PredictionAngle); }
        }
        if (Kind == MGKIND.WATERSHARD)
        {
            w.Put(ShardSeed); w.Put((byte)(Trail?.Length ?? 0));
            if (Trail != null) foreach (var t in Trail) { w.Put(t.x); w.Put(t.y); w.Put(t.z); w.Put(t.w); }
        }
        w.Put(X); w.Put(Y); w.Put(Z); w.Put(Angle); w.Put(ToX); w.Put(ToY); w.Put(ToZ); w.Put(ToAngle);
        w.Put(CenterX); w.Put(CenterY); w.Put(Aim); w.Put(Boost); w.Put(Radius);
        w.Put(AimX); w.Put(AimY); w.Put(TargetX); w.Put(TargetY);
        if (Action is not (MagicAction.Particle or MagicAction.StopParticle or MagicAction.ActorParticle or MagicAction.ActorStop)) return;
        w.Put(Effect); w.Put((byte)Follow); w.Put(Detached);
        w.Put((byte)(Variables?.Length ?? 0));
        if (Variables != null) foreach (var v in Variables) { w.Put(v.Key); w.Put(v.Value); }
    }

    internal static MagicEvent Read(NetDataReader r, bool enemy = false, bool enemyEffect = false)
    {
        var e = new MagicEvent { Action = (MagicAction)r.GetByte(), Kind = (MGKIND)r.GetInt(), Serial = r.GetInt(), Tick = r.GetInt() };
        if ((enemy ? e.Action is not (MagicAction.Frame or MagicAction.End) : !Supported(e.Kind)) || e.Action > MagicAction.ActorStop || e.Serial < 0 || e.Tick < 0 ||
            (e.Action >= MagicAction.ActorParticle && e.Kind != MGKIND.BASIC_SHOT)) throw new InvalidDataException("Invalid magic object.");
        if (e.Action == MagicAction.End) return e;
        e.Phase = r.GetInt(); e.Flags = r.GetInt(); e.HitFlags = r.GetInt(); e.T = Value(r); e.CastTime = Value(r);
        e.DrawSeed = r.GetInt(); e.DrawAge = Value(r); e.CircleVisible = r.GetBool();
        int shapes = r.GetByte();
        if (shapes > 16) throw new InvalidDataException("Invalid magic shape count.");
        if (shapes > 0) e.Shapes = new MagicShape[shapes];
        for (int i = 0; i < shapes; i++) e.Shapes[i] = MagicShape.Read(r);
        if (e.Kind == MGKIND.BLACKHOLE && (e.Prediction = r.GetBool()))
        { e.PredictionX = Value(r); e.PredictionY = Value(r); e.PredictionAngle = Value(r); }
        if (e.Kind == MGKIND.WATERSHARD)
        {
            e.ShardSeed = r.GetUInt();
            int n = r.GetByte();
            if (n > 5) throw new InvalidDataException("Invalid shard trail.");
            e.Trail = new UnityEngine.Vector4[n];
            for (int i = 0; i < n; i++) e.Trail[i] = new UnityEngine.Vector4(Value(r), Value(r), Value(r), Value(r));
        }
        e.X = Value(r); e.Y = Value(r); e.Z = Value(r); e.Angle = Value(r);
        e.ToX = Value(r); e.ToY = Value(r); e.ToZ = Value(r); e.ToAngle = Value(r);
        e.CenterX = Value(r); e.CenterY = Value(r); e.Aim = Value(r); e.Boost = Value(r); e.Radius = Value(r);
        e.AimX = Value(r); e.AimY = Value(r); e.TargetX = Value(r); e.TargetY = Value(r);
        if (e.Action is not (MagicAction.Particle or MagicAction.StopParticle or MagicAction.ActorParticle or MagicAction.ActorStop)) return e;
        e.Effect = r.GetString(64); e.Follow = r.GetByte(); e.Detached = r.GetBool();
        int count = r.GetByte();
        var allowed = enemyEffect ? EnemyEffects.Keys : e.Action >= MagicAction.ActorParticle ? PlayerParticles.Keys : MagicParticles.Allowed;
        if (count > 32 || !allowed.Contains(e.Effect) || (e.Action == MagicAction.ActorParticle && (e.Flags & ~15) != 0) || !Enum.IsDefined(typeof(XX.PTCThread.StFollow), (XX.PTCThread.StFollow)e.Follow))
            throw new InvalidDataException("Invalid magic particle.");
        e.Variables = new KeyValuePair<string, float>[count];
        for (int i = 0; i < count; i++) e.Variables[i] = new KeyValuePair<string, float>(r.GetString(48), Value(r));
        return e;
    }

    internal static float Value(NetDataReader r)
    {
        float v = r.GetFloat();
        if (!float.IsFinite(v)) throw new InvalidDataException("Nonfinite visual coordinate.");
        return v;
    }
}
