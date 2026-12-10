using System.Collections.Generic;
using nel;
using m2d;
using UnityEngine;
using XX;

namespace CradleNoels.Shadow;

// A detached MagicItem supplies the original draw delegates and particle coordinates. It is never added to MGC,
// never gets a ray, and never runs the skill, collision, AI, damage, dropper or explosion simulation.
internal sealed class MagicReplay
{
    private readonly MagicItem visual;
    private readonly MgFDHolder drawer;
    private readonly MgWaterShard.ShardFamily water;
    private MgWaterShard.ShardFamily.ShItem shard;
    private bool disposed, prediction;
    private Vector2 predictionStart;
    private float predictionAngle;

    private MagicReplay(ShadowNoel owner, MagicEvent step)
    {
        var mgc = owner.NM2D.MGC;
        visual = new MagicItem(mgc) { Caster = owner, id = step.Serial, kind = step.Kind };
        mgc.OHoldFD.TryGetValue(step.Kind, out drawer);
        visual.Mn = mgc.Notf.Get(step.Kind, true)?.Duplicate();
        Copy(step);
        if (visual.isPreparingCircle) visual.type = 1;
        else if (drawer is MgWaterShard shardDrawer)
        {
            water = new MgWaterShard.ShardFamily(shardDrawer);
            visual.Other = water;
            shard = new MgWaterShard.ShardFamily.ShItem(visual);
            shard.Prepare(water);
            for (int i = 0; i < 8; i++) water.AMh.Add(shard);
        }
        else if (drawer is MgBlackHole hole)
        {
            var data = new MgBlackHole.BHAssist(hole) { Mg = visual };
            data.Dr.PrepareKaku();
            hole.EfpAppearShift ??= new EfParticleOnce("mgblackhole_appear_shift_halo");
            visual.Other = data;
        }
        else if (drawer is MgFlowerCircle flower) visual.Other = new MgFlowerCircle.FCAssist(flower) { Mg = visual };
        else if (drawer is MgFireBall fire) visual.Other = new MgFireBall.FireBallAssist(fire) { Mg = visual };
        else if (drawer is MgItemBomb bomb) visual.Other = new MgItemBomb.MgBombMem { Mg = visual, Con = bomb };
        visual.Ed = owner.Mp.setED("CradleNoelsMagic", Draw);
    }

    private void Copy(MagicEvent e)
    {
        prediction = e.Prediction; predictionStart = new Vector2(e.PredictionX, e.PredictionY); predictionAngle = e.PredictionAngle;
        if (e.Shapes != null && visual.Mn != null)
            for (int i = 0; i < e.Shapes.Length && i < visual.Mn.Count; i++) e.Shapes[i].Apply(visual.Mn.GetHit(i));
        visual.phase = e.Phase; visual.flags = e.Flags; visual.hittype = (MGHIT)e.HitFlags;
        visual.t = e.T; visual.casttime = e.CastTime; visual.sx = e.X; visual.sy = e.Y; visual.sz = e.Z; visual.sa = e.Angle;
        visual.dx = e.ToX; visual.dy = e.ToY; visual.dz = e.ToZ; visual.da = e.ToAngle;
        visual.Cen = new Vector2(e.CenterX, e.CenterY); visual.aim_agR = e.Aim; visual.circle_radius = e.Radius;
        visual.PosA = new Vector2(e.AimX, e.AimY); visual.PosT = new Vector2(e.TargetX, e.TargetY);
        visual.calced_aim_pos = visual.calced_target_pos = true;
        if (e.CircleVisible && visual.isPreparingCircle && !visual.is_sleep)
        {
            visual.DrInj ??= visual.MGC.makeInjectDrawer(visual, "draw_magic_circle",
                new MeshDrawerInfo("", false, BLEND.ADD, MTR.MIiconP, 0), MagicItem.FD_DrawMagicCircle);
        }
        else if (visual.DrInj != null) visual.DrInj = visual.MGC.releaseInjectDrawer(visual.DrInj);
        if (visual.Other is MgFireBall.FireBallAssist fire) { fire.boost_level_ = e.Boost; fire.charge_t = 60f; }
        if (visual.Ed != null) { visual.Ed.t = e.DrawAge; visual.Ed.f0 = e.DrawSeed; }
        if (water != null)
        {
            if (shard.DrShard.ran0 != e.ShardSeed)
            {
                shard.DrShard.ran0 = e.ShardSeed;
                shard.DrShard.PrepareKaku();
            }
            shard.APosTrace.Clear();
            if (e.Trail != null) foreach (var t in e.Trail) shard.APosTrace.Add(new Vector4(t.x, t.y, t.z, visual.Mp.floort - t.w));
        }
        if (visual.Other is MgItemBomb.MgBombMem bomb) bomb.Stroker.Add(e.X, e.Y);
    }

    private bool Draw(EffectItem ef, M2DrawBinder binder)
    {
        if (disposed) return false;
        visual.Ef = ef;
        var pos = visual.getEffectPos(); ef.x = pos.x; ef.y = pos.y;
        if (visual.type == 1 || water != null || drawer == null) return true;
        if (prediction && visual.Mn != null)
        {
            var mesh = ef.GetMesh("", MTRX.MtrMeshNormal, true);
            visual.Mn.drawTo(mesh, visual.Mp, predictionStart, 0f, predictionAngle, visual.hit_pr, visual.t);
        }
        if (drawer is MgBlackHole hole && visual.phase == 30)
        {
            float age = ef.af, z = ef.z;
            ef.af = visual.t; ef.z = 0;
            hole.drawEffectHole(ef, visual);
            ef.af = age; ef.z = z;
            drawer.draw(visual, 0f);
        }
        else drawer.draw(visual, 0f);
        return true;
    }

    private void Release()
    {
        disposed = true;
        visual.hittype = MGHIT.KILLED;
        visual.killEffect();
        if (water != null) { shard.Release(water); water.AMh.Clear(); }
        if (visual.DrInj != null) visual.MGC.releaseInjectDrawer(visual.DrInj);
        visual.Ed?.destruct();
    }

    internal static void Kill(ShadowNoel owner)
    {
        foreach (var copy in owner.VisualMagic.Values) copy.Release();
        owner.VisualMagic.Clear();
    }

    internal static void Apply(ShadowNoel owner, MagicEvent e)
    {
        if (e.Action is MagicAction.ActorParticle or MagicAction.ActorStop) { PlayerParticles.Replay(owner, e); return; }
        var copies = owner.VisualMagic;
        copies.TryGetValue(e.Serial, out var copy);
        if (e.Action == MagicAction.End)
        {
            if (copy != null) { copies.Remove(e.Serial); copy.Release(); }
            return;
        }
        if (copy == null) copies[e.Serial] = copy = new MagicReplay(owner, e);
        copy.Copy(e);
        if (e.Action == MagicAction.ClearParticles) copy.visual.killEffect();
        else if (e.Action == MagicAction.StopParticle) copy.visual.killPtc(e.Effect, e.Detached);
        else if (e.Action == MagicAction.Particle)
        {
            if (e.Variables != null) foreach (var v in e.Variables) copy.visual.PtcVar(v.Key, v.Value);
            copy.visual.PtcST(e.Effect, (PTCThread.StFollow)e.Follow, e.Detached);
        }
    }
}
