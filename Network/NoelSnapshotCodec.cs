using System;
using System.Linq;
using CradleNoels.Shadow;
using LiteNetLib.Utils;
using UnityEngine;

namespace CradleNoels.Network;

// Wire format of one player's state stream: [flags][group mask][the groups named by the mask, in bit order].
// Only groups whose quantized values changed since the previous packet are written, and positions are absolute, so a lost
// packet costs one frame of motion. A keyframe (every group) goes out first and then once a second, which repairs any
// one-off change (a new pose, a weapon swap) that was in a lost packet.
internal static class SnapshotGroups
{
    internal const int Map = 1, Position = 2, Pose = 4, Aim = 8, Flags = 16, Vitals = 32, MaxVitals = 64, State = 128,
        Cane = 256, Magic = 512, Timers = 1024, Shield = 2048;
    internal const int Animation = 4096, Status = 8192;
    internal const int All = 16383;
    internal const byte Keyframe = 1;
    internal const float PositionScale = 32f;   // 1/32 cell
    internal const float AngleScale = 1000f;
    internal const float TimeScale = 4f;
    internal const float HoldScale = 8f;
    internal const float ShieldScale = 256f;
    internal const double KeyframeSeconds = 1.0;

    internal static ushort U(float value, float scale) => (ushort)Mathf.Clamp(Mathf.RoundToInt(value * scale), 0, ushort.MaxValue);
    internal static short S(float value, float scale) => (short)Mathf.Clamp(Mathf.RoundToInt(value * scale), short.MinValue, short.MaxValue);
    internal static ushort Count(int value) => (ushort)Mathf.Clamp(value, 0, ushort.MaxValue);
}

/// <summary>A snapshot reduced to what travels: the encoder compares these, the decoder fills a snapshot from them.</summary>
internal sealed class QuantizedNoel
{
    internal string Map = "", Pose = "", Cane = "";
    internal ushort X, Y, Hp, Mp, MaxHp, MaxMp, MagicHold;
    internal int State, AnimationFrame, FrozenState;
    internal uint Decline;
    internal float StateTime, PlaybackSpeed;
    internal byte FrozenLevel, StoneLevel, Outfit;
    internal NoelStatus[] Statuses = Array.Empty<NoelStatus>();
    internal short MagicT, EvadeT, HoldT;
    internal byte Aim, Flags, CaneGrade;
    internal sbyte ShieldState;
    internal short MagicAgR, ShieldX, ShieldY, ShieldScale, ShieldAlpha, ShieldCenterX, ShieldCenterY, ShieldTilt, ShieldHitTime, ShieldHitAngle;
    internal float ShieldPow, ShieldLimit;
    internal bool ShieldDrawBehind;
    internal sbyte MagicHoldAim;

    internal static QuantizedNoel From(NoelSnapshot s)
    {
        byte flags = (byte)((s.IsCrouch ? 1 : 0) | (s.ChantMagic ? 2 : 0) | (s.IsEvadeO ? 4 : 0) | (s.IsAtkO ? 8 : 0) | (s.ChantCompleted ? 16 : 0));
        return new QuantizedNoel
        {
            Map = s.MapKey ?? "", Pose = s.Pose ?? "", Cane = s.CaneKey ?? "",
            X = SnapshotGroups.U(s.X, SnapshotGroups.PositionScale), Y = SnapshotGroups.U(s.Y, SnapshotGroups.PositionScale),
            Hp = SnapshotGroups.Count(s.Hp), Mp = SnapshotGroups.Count(s.Mp), MaxHp = SnapshotGroups.Count(s.MaxHp), MaxMp = SnapshotGroups.Count(s.MaxMp),
            State = s.State, Aim = (byte)Mathf.Clamp(s.Aim, 0, 255), Flags = flags,
            StateTime = s.StateTime, AnimationFrame = s.AnimationFrame, Decline = s.Decline, PlaybackSpeed = s.PlaybackSpeed,
            FrozenState = s.FrozenState, FrozenLevel = s.FrozenLevel, StoneLevel = s.StoneLevel, Outfit = s.Outfit, Statuses = s.Statuses,
            CaneGrade = (byte)Mathf.Clamp(s.CaneGrade, 0, 255),
            MagicAgR = SnapshotGroups.S(s.MagicAgR, SnapshotGroups.AngleScale), MagicHold = SnapshotGroups.U(s.MagicHold, SnapshotGroups.HoldScale),
            MagicT = SnapshotGroups.S(s.MagicT, SnapshotGroups.TimeScale), MagicHoldAim = (sbyte)Mathf.Clamp(s.MagicHoldAim, sbyte.MinValue, sbyte.MaxValue),
            EvadeT = SnapshotGroups.S(s.EvadeT, SnapshotGroups.TimeScale), HoldT = SnapshotGroups.S(s.HoldT, SnapshotGroups.TimeScale),
            ShieldX = SnapshotGroups.S(s.ShieldShiftX, SnapshotGroups.ShieldScale), ShieldY = SnapshotGroups.S(s.ShieldShiftY, SnapshotGroups.ShieldScale),
            ShieldScale = SnapshotGroups.S(s.ShieldScale, SnapshotGroups.ShieldScale),
            ShieldPow = s.ShieldPow, ShieldLimit = s.ShieldLimit,
            ShieldAlpha = SnapshotGroups.S(s.ShieldAlpha, SnapshotGroups.ShieldScale),
            ShieldCenterX = SnapshotGroups.S(s.ShieldCenterX, SnapshotGroups.PositionScale),
            ShieldCenterY = SnapshotGroups.S(s.ShieldCenterY, SnapshotGroups.PositionScale),
            ShieldTilt = SnapshotGroups.S(s.ShieldTilt, SnapshotGroups.AngleScale),
            ShieldHitTime = SnapshotGroups.S(s.ShieldHitTime, SnapshotGroups.TimeScale),
            ShieldHitAngle = SnapshotGroups.S(s.ShieldHitAngle, SnapshotGroups.AngleScale),
            ShieldDrawBehind = s.ShieldDrawBehind,
            ShieldState = (sbyte)s.ShieldState
        };
    }

    internal void CopyTo(NoelSnapshot s)
    {
        s.MapKey = Map; s.Pose = Pose; s.CaneKey = Cane;
        s.X = X / SnapshotGroups.PositionScale; s.Y = Y / SnapshotGroups.PositionScale;
        s.Hp = Hp; s.Mp = Mp; s.MaxHp = MaxHp; s.MaxMp = MaxMp; s.State = State; s.Aim = Aim; s.CaneGrade = CaneGrade;
        s.IsCrouch = (Flags & 1) != 0; s.ChantMagic = (Flags & 2) != 0; s.IsEvadeO = (Flags & 4) != 0; s.IsAtkO = (Flags & 8) != 0; s.ChantCompleted = (Flags & 16) != 0;
        s.MagicAgR = MagicAgR / SnapshotGroups.AngleScale; s.MagicHold = MagicHold / SnapshotGroups.HoldScale;
        s.MagicT = MagicT / SnapshotGroups.TimeScale; s.MagicHoldAim = MagicHoldAim;
        s.EvadeT = EvadeT / SnapshotGroups.TimeScale; s.HoldT = HoldT / SnapshotGroups.TimeScale;
        s.ShieldShiftX = ShieldX / SnapshotGroups.ShieldScale; s.ShieldShiftY = ShieldY / SnapshotGroups.ShieldScale;
        s.ShieldScale = ShieldScale / SnapshotGroups.ShieldScale;
        s.ShieldPow = ShieldPow; s.ShieldLimit = ShieldLimit;
        s.ShieldAlpha = ShieldAlpha / SnapshotGroups.ShieldScale;
        s.ShieldCenterX = ShieldCenterX / SnapshotGroups.PositionScale; s.ShieldCenterY = ShieldCenterY / SnapshotGroups.PositionScale;
        s.ShieldTilt = ShieldTilt / SnapshotGroups.AngleScale; s.ShieldHitAngle = ShieldHitAngle / SnapshotGroups.AngleScale;
        s.ShieldHitTime = ShieldHitTime / SnapshotGroups.TimeScale; s.ShieldDrawBehind = ShieldDrawBehind;
        s.ShieldState = ShieldState;
        s.StateTime = StateTime; s.AnimationFrame = AnimationFrame; s.Decline = Decline; s.PlaybackSpeed = PlaybackSpeed;
        s.FrozenState = FrozenState; s.FrozenLevel = FrozenLevel; s.StoneLevel = StoneLevel; s.Outfit = Outfit; s.Statuses = Statuses;
    }

    /// <summary>Bit set of the groups in which the two states differ.</summary>
    internal int Diff(QuantizedNoel o)
    {
        if (o == null) return SnapshotGroups.All;
        int m = 0;
        if (StateTime != o.StateTime || AnimationFrame != o.AnimationFrame || Decline != o.Decline || PlaybackSpeed != o.PlaybackSpeed || Outfit != o.Outfit) m |= SnapshotGroups.Animation;
        if (FrozenState != o.FrozenState || FrozenLevel != o.FrozenLevel || StoneLevel != o.StoneLevel || !Statuses.SequenceEqual(o.Statuses)) m |= SnapshotGroups.Status;
        if (Map != o.Map) m |= SnapshotGroups.Map;
        if (X != o.X || Y != o.Y) m |= SnapshotGroups.Position;
        if (Pose != o.Pose) m |= SnapshotGroups.Pose;
        if (Aim != o.Aim) m |= SnapshotGroups.Aim;
        if (Flags != o.Flags) m |= SnapshotGroups.Flags;
        if (Hp != o.Hp || Mp != o.Mp) m |= SnapshotGroups.Vitals;
        if (MaxHp != o.MaxHp || MaxMp != o.MaxMp) m |= SnapshotGroups.MaxVitals;
        if (State != o.State) m |= SnapshotGroups.State;
        if (Cane != o.Cane || CaneGrade != o.CaneGrade) m |= SnapshotGroups.Cane;
        if (MagicAgR != o.MagicAgR || MagicHold != o.MagicHold || MagicT != o.MagicT || MagicHoldAim != o.MagicHoldAim) m |= SnapshotGroups.Magic;
        if (EvadeT != o.EvadeT || HoldT != o.HoldT) m |= SnapshotGroups.Timers;
        if (ShieldX != o.ShieldX || ShieldY != o.ShieldY || ShieldScale != o.ShieldScale || ShieldPow != o.ShieldPow || ShieldState != o.ShieldState
            || ShieldLimit != o.ShieldLimit || ShieldAlpha != o.ShieldAlpha || ShieldCenterX != o.ShieldCenterX || ShieldCenterY != o.ShieldCenterY
            || ShieldTilt != o.ShieldTilt || ShieldHitTime != o.ShieldHitTime || ShieldHitAngle != o.ShieldHitAngle || ShieldDrawBehind != o.ShieldDrawBehind)
            m |= SnapshotGroups.Shield;
        return m;
    }

    internal void Write(NetDataWriter w, int mask)
    {
        if ((mask & SnapshotGroups.Animation) != 0) { w.Put(StateTime); w.Put(AnimationFrame); w.Put(Decline); w.Put(PlaybackSpeed); w.Put(Outfit); }
        if ((mask & SnapshotGroups.Status) != 0) { w.Put(FrozenState); w.Put(FrozenLevel); w.Put(StoneLevel); NoelStatus.Write(w, Statuses); }
        if ((mask & SnapshotGroups.Map) != 0) w.Put(Map);
        if ((mask & SnapshotGroups.Position) != 0) { w.Put(X); w.Put(Y); }
        if ((mask & SnapshotGroups.Pose) != 0) w.Put(Pose);
        if ((mask & SnapshotGroups.Aim) != 0) w.Put(Aim);
        if ((mask & SnapshotGroups.Flags) != 0) w.Put(Flags);
        if ((mask & SnapshotGroups.Vitals) != 0) { w.Put(Hp); w.Put(Mp); }
        if ((mask & SnapshotGroups.MaxVitals) != 0) { w.Put(MaxHp); w.Put(MaxMp); }
        if ((mask & SnapshotGroups.State) != 0) w.Put(State);
        if ((mask & SnapshotGroups.Cane) != 0) { w.Put(Cane); w.Put(CaneGrade); }
        if ((mask & SnapshotGroups.Magic) != 0) { w.Put(MagicAgR); w.Put(MagicHold); w.Put(MagicT); w.Put(MagicHoldAim); }
        if ((mask & SnapshotGroups.Timers) != 0) { w.Put(EvadeT); w.Put(HoldT); }
        if ((mask & SnapshotGroups.Shield) != 0)
        {
            w.Put(ShieldX); w.Put(ShieldY); w.Put(ShieldScale); w.Put(ShieldPow); w.Put(ShieldState);
            w.Put(ShieldLimit); w.Put(ShieldAlpha); w.Put(ShieldCenterX); w.Put(ShieldCenterY);
            w.Put(ShieldTilt); w.Put(ShieldHitTime); w.Put(ShieldHitAngle); w.Put(ShieldDrawBehind);
        }
    }

    internal void Read(NetDataReader r, int mask)
    {
        if ((mask & SnapshotGroups.Animation) != 0)
        {
            StateTime = r.GetFloat(); AnimationFrame = r.GetInt(); Decline = r.GetUInt(); PlaybackSpeed = r.GetFloat(); Outfit = r.GetByte();
            if (!float.IsFinite(StateTime) || !float.IsFinite(PlaybackSpeed) || AnimationFrame < 0) throw new System.IO.InvalidDataException();
        }
        if ((mask & SnapshotGroups.Status) != 0) { FrozenState = r.GetInt(); FrozenLevel = r.GetByte(); StoneLevel = r.GetByte(); Statuses = NoelStatus.Read(r); }
        if ((mask & SnapshotGroups.Map) != 0) Map = r.GetString(64);
        if ((mask & SnapshotGroups.Position) != 0) { X = r.GetUShort(); Y = r.GetUShort(); }
        if ((mask & SnapshotGroups.Pose) != 0) Pose = r.GetString(64);
        if ((mask & SnapshotGroups.Aim) != 0) Aim = r.GetByte();
        if ((mask & SnapshotGroups.Flags) != 0) Flags = r.GetByte();
        if ((mask & SnapshotGroups.Vitals) != 0) { Hp = r.GetUShort(); Mp = r.GetUShort(); }
        if ((mask & SnapshotGroups.MaxVitals) != 0) { MaxHp = r.GetUShort(); MaxMp = r.GetUShort(); }
        if ((mask & SnapshotGroups.State) != 0) State = r.GetInt();
        if ((mask & SnapshotGroups.Cane) != 0) { Cane = r.GetString(64); CaneGrade = r.GetByte(); }
        if ((mask & SnapshotGroups.Magic) != 0) { MagicAgR = r.GetShort(); MagicHold = r.GetUShort(); MagicT = r.GetShort(); MagicHoldAim = r.GetSByte(); }
        if ((mask & SnapshotGroups.Timers) != 0) { EvadeT = r.GetShort(); HoldT = r.GetShort(); }
        if ((mask & SnapshotGroups.Shield) != 0)
        {
            ShieldX = r.GetShort(); ShieldY = r.GetShort(); ShieldScale = r.GetShort(); ShieldPow = r.GetFloat(); ShieldState = r.GetSByte();
            ShieldLimit = r.GetFloat(); ShieldAlpha = r.GetShort(); ShieldCenterX = r.GetShort(); ShieldCenterY = r.GetShort();
            ShieldTilt = r.GetShort(); ShieldHitTime = r.GetShort(); ShieldHitAngle = r.GetShort(); ShieldDrawBehind = r.GetBool();
            if (!float.IsFinite(ShieldPow) || !float.IsFinite(ShieldLimit) || ShieldLimit <= 0f)
                throw new System.IO.InvalidDataException("Invalid shield power or capacity.");
        }
    }
}

/// <summary>Writes the local player's stream. One instance per sender.</summary>
internal sealed class NoelSnapshotEncoder
{
    private QuantizedNoel last;
    private double lastKeyframe;

    internal void Reset() => last = null;

    /// <summary>Appends the packet body for <paramref name="snapshot"/>; false (and nothing written) when nothing changed.</summary>
    internal bool Write(NetDataWriter w, NoelSnapshot snapshot, double now)
    {
        var current = QuantizedNoel.From(snapshot);
        bool key = last == null || now - lastKeyframe >= SnapshotGroups.KeyframeSeconds;
        int mask = key ? SnapshotGroups.All : current.Diff(last);
        if (mask == 0) return false;
        if (key) lastKeyframe = now;
        w.Put(key ? SnapshotGroups.Keyframe : (byte)0);
        w.Put((ushort)mask);
        current.Write(w, mask);
        last = current;
        return true;
    }
}

/// <summary>Rebuilds one remote player's stream. Deltas are ignored until the first keyframe has arrived.</summary>
internal sealed class NoelSnapshotDecoder
{
    private readonly QuantizedNoel state = new();
    private bool synced;

    /// <summary>The latest state; the same object is updated in place.</summary>
    internal NoelSnapshot Current { get; } = new();

    internal bool Read(NetDataReader r)
    {
        byte flags = r.GetByte();
        int mask = r.GetUShort();
        if ((flags & SnapshotGroups.Keyframe) != 0) synced = true;
        else if (!synced) return false;
        if ((mask & ~SnapshotGroups.All) != 0) throw new System.IO.InvalidDataException();
        state.Read(r, mask);
        state.CopyTo(Current);
        return true;
    }
}
