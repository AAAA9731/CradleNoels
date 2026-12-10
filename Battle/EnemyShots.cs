using System;
using System.Collections.Generic;
using System.Linq;
using LiteNetLib.Utils;
using m2d;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

// A projectile is drawn from a sample taken after the caster's simulation step. Draw-only objects are never inserted into MGC.
internal sealed class EnemyShot
{
    internal int Caster, Attribute, WaveAim;
    internal float WaveAngle, GroundAge, VelocityX, Radius, DeltaX, DeltaY;
    internal MagicEvent Magic;
    internal string DrawMethod;
    internal float MissileScale;
    internal bool RoundedBeam;
    internal Vector2[] Trail;
    internal Vector2[] SpiderBullets;
    internal (int slot, BossShotRay ray)[] ClashRays;
    internal bool SpiderTrap, Compressed;
    internal float TrapAge, TrapVibration;
    internal void Write(NetDataWriter w)
    {
        w.Put(Caster); Magic.Write(w);
        if (Magic.Action == MagicAction.End) return;
        w.Put(Attribute); w.Put(WaveAim); w.Put(WaveAngle); w.Put(GroundAge); w.Put(VelocityX); w.Put(Radius); w.Put(DeltaX); w.Put(DeltaY);
        w.Put(DrawMethod ?? ""); w.Put(MissileScale); w.Put(RoundedBeam); w.Put((byte)(Trail?.Length ?? 0));
        if (Trail != null) foreach (var p in Trail) { w.Put(p.x); w.Put(p.y); }
        w.Put(SpiderBullets != null);
        if (SpiderBullets != null)
        {
            w.Put((ushort)SpiderBullets.Length);
            foreach (var p in SpiderBullets) { w.Put(p.x); w.Put(p.y); }
        }
        w.Put(SpiderTrap);
        if (SpiderTrap) { w.Put(Compressed); w.Put(TrapAge); w.Put(TrapVibration); }
        w.Put((ushort)(ClashRays?.Length ?? 0));
        if (ClashRays != null)
            foreach (var (slot, ray) in ClashRays) { w.Put(slot); ray.Write(w); }
    }

    internal static EnemyShot Read(NetDataReader r)
    {
        var s = new EnemyShot { Caster = r.GetInt(), Magic = MagicEvent.Read(r, enemy: true) };
        if (s.Caster <= 0) throw new System.IO.InvalidDataException();
        if (s.Magic.Action != MagicAction.End)
        {
            s.Attribute = r.GetInt(); s.WaveAim = r.GetInt(); s.WaveAngle = MagicEvent.Value(r); s.GroundAge = MagicEvent.Value(r);
            s.VelocityX = MagicEvent.Value(r); s.Radius = MagicEvent.Value(r); s.DeltaX = MagicEvent.Value(r); s.DeltaY = MagicEvent.Value(r);
            s.DrawMethod = r.GetString(80); s.MissileScale = MagicEvent.Value(r); s.RoundedBeam = r.GetBool();
            int n = r.GetByte(); if (n > 10) throw new System.IO.InvalidDataException();
            if (n > 0) s.Trail = new Vector2[n];
            for (int i = 0; i < n; i++) s.Trail[i] = new Vector2(MagicEvent.Value(r), MagicEvent.Value(r));
            if (r.GetBool())
            {
                int count = r.GetUShort();
                if (count > 512) throw new System.IO.InvalidDataException();
                s.SpiderBullets = new Vector2[count];
                for (int i = 0; i < count; i++) s.SpiderBullets[i] = new Vector2(MagicEvent.Value(r), MagicEvent.Value(r));
            }
            s.SpiderTrap = r.GetBool();
            if (s.SpiderTrap)
            {
                s.Compressed = r.GetBool();
                s.TrapAge = MagicEvent.Value(r);
                s.TrapVibration = MagicEvent.Value(r);
            }
            int rays = r.GetUShort();
            if (rays > BossShotClashes.MaxSamples) throw new System.IO.InvalidDataException();
            if (rays > 0) s.ClashRays = new (int, BossShotRay)[rays];
            for (int i = 0; i < rays; i++)
            {
                int slot = r.GetInt();
                if (slot < 0) throw new System.IO.InvalidDataException();
                s.ClashRays[i] = (slot, BossShotRay.Read(r));
            }
        }
        RoomWire.CheckEnd(r);
        return s;
    }
}

internal static class EnemyShots
{
    private static readonly Dictionary<(int owner, int serial), Visual> copies = new();
    private static readonly Dictionary<int, EnemyShot> sent = new();
    private static readonly HashSet<int> seen = new();
    private static readonly Dictionary<(int, int), EnemyShot> pending = new();
    private static readonly Queue<(int owner, EnemyShot shot)> bossShots = new();
    private static RoomSession battleRoom;

    internal static MagicItem Emitter(int owner, int id) => copies.TryGetValue((owner, id), out var copy) ? copy.Emitter : null;
    internal static void Receive(int owner, EnemyShot s)
    {
        if (EnemySync.BossRound) bossShots.Enqueue((owner, s));
        else pending[(owner, s.Magic.Serial)] = s;
    }

    internal static void ApplyIncoming(PRNoel pr)
    {
        while (bossShots.TryPeek(out var item) && item.shot.Magic.Tick <= MatchClock.Frame)
        {
            bossShots.Dequeue();
            pending[(item.owner, item.shot.Magic.Serial)] = item.shot;
        }
        foreach (var pair in pending.ToArray())
        {
            var key = pair.Key;
            var s = pair.Value;
            if (s.Magic.Action == MagicAction.End)
            {
                if (copies.Remove(key, out var old)) old.Dispose();
            }
            else if (copies.TryGetValue(key, out var existing)) existing.Apply(s);
            else if (EnemySync.Find(key.Item1, s.Caster) is NelEnemy e && !e.destructed)
            {
                var v = copies[key] = new Visual(e, s, pr.NM2D.MGC);
                v.Apply(s);
            }
            else continue;
            pending.Remove(key);
        }

    }

    internal static void CheckClashes(M2Ray local, BossShotRay attack)
    {
        if (battleRoom == null) return;
        foreach (var copy in copies.Values)
            if (copy.Sample?.ClashRays is { Length: > 0 })
                BossShotClashes.Report(copy.Sample, local, attack, battleRoom);
    }

    internal static void Tick(PRNoel pr, RoomSession room)
    {
        battleRoom = room;
        ApplyIncoming(pr);
        if (EnemySync.BossRound && !room.Room.IsHost)
        {
            foreach (var ray in pr.NM2D.MGC.getCohitableRayList()) BossShotClashes.CheckLocal(ray);
            return;
        }
        if (!EnemySync.BossRound && (MatchClock.Frame & 1) != 0) return;
        seen.Clear();
        pr.NM2D.MGC.countMg((mg, _) =>
        {
            if (mg.killed || mg.Caster is not NelEnemy enemy || EnemySync.Serial(enemy) is not int id ||
                mg.kind is MGKIND.TACKLE or MGKIND.ENEMYSINK_TO_PR || mg.Ed == null ||
                BossSync.HeldMagic(enemy, mg.kind)) return false;
            var s = new EnemyShot { Caster = id, Magic = MagicWatch.Capture(mg, MagicAction.Frame),
                Attribute = (int)(mg.Atk0?.attr ?? MGATTR.NORMAL), GroundAge = mg.Dro?.af_ground ?? -1,
                VelocityX = mg.Dro?.vx ?? 0f, Radius = mg.Ray?.radius_map ?? 0.15f,
                DeltaX = mg.Ray?.difmapx ?? 0f, DeltaY = mg.Ray?.difmapy ?? 0f };
            s.DrawMethod = mg.fnDrawMain?.Method.Name;
            if (EnemySync.BossRound) s.ClashRays = BossShotClashes.Capture(mg.id, mg.phase, MatchClock.Frame);
            if (enemy is NelNBossSpider spider && ReferenceEquals(spider.ConMgTrapShot.MgB, mg))
            {
                var bullets = spider.ConMgTrapShot;
                s.SpiderBullets = new Vector2[Math.Min(bullets.Length, 512)];
                for (int i = 0; i < s.SpiderBullets.Length; i++)
                    s.SpiderBullets[i] = new Vector2(bullets.AItems[i].x, bullets.AItems[i].y);
            }
            if (mg.Other is MgBsSpiderTrap.MEM trap)
            {
                s.SpiderTrap = true;
                s.Compressed = trap.compressed;
                s.TrapAge = trap.t_web;
                s.TrapVibration = trap.t_vib;
            }
            if (mg.Other is MgNGroundShockwave.GswMem wave) { s.WaveAim = (int)wave.a; s.WaveAngle = wave.dep_agR; }
            if (mg.Other is MgEnMissile.MispAssist mis) s.MissileScale = mis.scale;
            if (mg.Other is MgNGeneralBeam.BeamMem beam) s.RoundedBeam = beam.Bi?.beam_kadomaru == true;
            if (mg.Other is MgHoneyCombTrajectory.OrbContainer orb)
            {
                var trail = orb.Stroker;
                s.Trail = new Vector2[trail.current_use];
                for (int i = 0; i < s.Trail.Length; i++) s.Trail[i] = trail.APos[(trail.start_index + i) % trail.APos.Length];
            }
            sent[mg.id] = s; seen.Add(mg.id); room.SendShot(s);
            return false;
        }, null);
        foreach (int id in sent.Keys.Where(k => !seen.Contains(k)).ToArray())
        {
            var s = sent[id]; s.Magic.Action = MagicAction.End; s.Magic.Tick = MatchClock.Frame;
            room.SendShot(s); sent.Remove(id);
        }
        if (EnemySync.BossRound) BossShotClashes.Prune(seen);
    }

    internal static void Forget(int owner)
    {
        foreach (var key in copies.Keys.Where(p => p.owner == owner).ToArray()) { copies[key].Dispose(); copies.Remove(key); }
        foreach (var key in pending.Keys.Where(p => p.Item1 == owner).ToArray()) pending.Remove(key);
    }

    internal static void Clear()
    {
        foreach (var v in copies.Values) v.Dispose();
        copies.Clear(); sent.Clear(); pending.Clear(); bossShots.Clear();
        battleRoom = null;
    }

    private sealed class Visual
    {
        private readonly MagicItem mg;
        private readonly MgFDHolder drawer;
        private EnemyShot shot;
        private readonly MagicItem.FnMagicRun customDraw;
        private bool failedDraw;
        internal Visual(NelEnemy caster, EnemyShot sample, MGContainer mgc)
        {
            var f = sample.Magic;
            customDraw = (caster, sample.DrawMethod) switch
            {
                (NelNFox a, nameof(NelNFox.MgDrawFireBall)) => a.MgDrawFireBall,
                (NelNFox a, nameof(NelNFox.MgDrawSplashBall)) => a.MgDrawSplashBall,
                (NelNFox a, nameof(NelNFox.MgDrawChaserBall)) => a.MgDrawChaserBall,
                (NelNFox a, nameof(NelNFox.MgDrawBreatheBall)) => a.MgDrawBreatheBall,
                (NelNGolem a, nameof(NelNGolem.MgDrawNormalShot)) => a.MgDrawNormalShot,
                (NelNUni a, nameof(NelNUni.MgDrawNormalShot)) => a.MgDrawNormalShot,
                (NelNSponge, nameof(NelNSponge.MgDrawNormalShot)) => NelNSponge.MgDrawNormalShot,
                (NelNMush a, nameof(NelNMush.MgDrawMushShot)) => a.MgDrawMushShot,
                (NelNGolemToyRainMaker a, nameof(NelNGolemToyRainMaker.MgDraw)) => a.MgDraw,
                (NelNMechGolem a, nameof(NelNMechGolem.MgDrawGunShot)) => a.MgDrawGunShot,
                (NelNBoss_Nusi a, nameof(NelNBoss_Nusi.MgRunDrawShot)) => a.MgRunDrawShot,
                (NelNBoss_Nusi a, nameof(NelNBoss_Nusi.MgRunDrawSpore)) => a.MgRunDrawSpore,
                (NelNBossSpider a, nameof(NelNBossSpider.fnDrawBasicShot)) => a.fnDrawBasicShot,
                (NelNBossSpider a, nameof(NelNBossSpider.fnDrawSplashShot)) => a.fnDrawSplashShot,
                (NelNBossSpider a, _) when sample.SpiderBullets != null => a.ConMgTrapShot.fnDraw,
                (NelNBossSpider a, _) when sample.SpiderTrap => a.ConMgTrap.draw,
                _ => null
            };
            mg = new MagicItem(mgc) { Caster = caster, id = f.Serial, kind = f.Kind, Atk0 = new NelAttackInfo() };
            if (f.Kind is MGKIND.CANDLE_SHOT or MGKIND.ICE_SHOT or MGKIND.WEB_SHOT or MGKIND.THUNDERBALL_SHOT or MGKIND.CEILDROP or
                MGKIND.STONEBULLET or MGKIND.IRONBALL or MGKIND.DROP_LIQUID_SHOT or MGKIND.GROUND_SHOCKWAVE or MGKIND.HONEYCOMB_TRAJECTORY or MGKIND.GENERAL_BEAM)
                mgc.OHoldFD.TryGetValue(f.Kind, out drawer);
            if (f.Kind == MGKIND.GROUND_SHOCKWAVE) mg.Other = new MgNGroundShockwave.GswMem();
            if (sample.SpiderTrap && caster is NelNBossSpider spider)
            {
                var trap = new MgBsSpiderTrap.MEM(spider.ConMgTrap) { Mg = mg };
                trap.DrNet.Prepare(120f, 120f, 6, 2, 0f, 0f, 0.15f, 0.75f);
                mg.Other = trap;
            }
            if (drawer is MgHoneyCombTrajectory honey) mg.Other = new MgHoneyCombTrajectory.OrbContainer(honey);
            if (drawer is MgNGeneralBeam beam) mg.Other = new MgNGeneralBeam.BeamMem(beam) { Bi = new MgNGeneralBeam.BeamInitializer(caster, (MGHIT)f.HitFlags, 0, null) };
            mg.Dro = new M2DropObject(caster.Mp.prepareDropCon());
            mg.Ed = caster.Mp.setED("CradleNoelsEnemyShot", Draw);
        }

        internal void Apply(EnemyShot s)
        {
            shot = s;
            var f = s.Magic;
            mg.phase = f.Phase; mg.flags = f.Flags; mg.hittype = (MGHIT)f.HitFlags; mg.t = f.T;
            mg.sx = f.X; mg.sy = f.Y; mg.sz = f.Z; mg.sa = f.Angle; mg.dx = f.ToX; mg.dy = f.ToY; mg.dz = f.ToZ; mg.da = f.ToAngle;
            mg.Cen = new Vector2(f.CenterX, f.CenterY); mg.PosA = new Vector2(f.AimX, f.AimY); mg.PosT = new Vector2(f.TargetX, f.TargetY);
            mg.aim_agR = f.Aim; mg.calced_aim_pos = mg.calced_target_pos = true; mg.Atk0.attr = (MGATTR)s.Attribute;
            mg.Dro.vx = s.VelocityX; mg.Dro.af_ground = s.GroundAge;
            if (s.SpiderBullets != null && mg.Caster is NelNBossSpider spider)
            {
                // This container's live MagicItem was removed from the guest. Only its native draw function uses these points.
                var bullets = spider.ConMgTrapShot;
                bullets.LEN = 0;
                foreach (var p in s.SpiderBullets)
                {
                    var bullet = bullets.Pop(24);
                    bullet.x = p.x; bullet.y = p.y;
                }
            }
            if (mg.Other is MgBsSpiderTrap.MEM trap)
            {
                trap.compressed = s.Compressed;
                trap.t_web = s.TrapAge;
                trap.t_vib = s.TrapVibration;
            }
            if (s.MissileScale > 0f && mg.Caster is NelEnemy missileOwner && missileOwner.AnmP != null)
            {
                if (mg.Other is not MgEnMissile.MispAssist)
                {
                    var sq = missileOwner.AnmP.getCurrentCharacter().getPoseByName("missile")?.getSequence(0);
                    if (sq != null) mg.Other = new MgEnMissile.MispAssist(null) { Sq = sq, MI = missileOwner.AnmP.getMI() };
                }
                if (mg.Other is MgEnMissile.MispAssist m) m.scale = s.MissileScale;
            }
            if (mg.Other is MgHoneyCombTrajectory.OrbContainer orb)
            {
                orb.Stroker.Clear(); if (s.Trail != null) foreach (var p in s.Trail) orb.Stroker.Add(p);
            }
            if (mg.Other is MgNGeneralBeam.BeamMem beam && f.Shapes?.Length > 0)
            {
                if (mg.Mn?.Count != f.Shapes.Length)
                {
                    mg.Mn = new MagicNotifiear(f.Shapes.Length);
                    foreach (var shape in f.Shapes) mg.Mn.AddHit(new MagicNotifiear.MnHit());
                }
                for (int i = 0; i < f.Shapes.Length; i++) f.Shapes[i].Apply(mg.Mn.GetHit(i));
                beam.Bi.Mn = mg.Mn; beam.Bi.beam_kadomaru = s.RoundedBeam;
            }
            mg.Ed.t = f.DrawAge; mg.Ed.f0 = f.DrawSeed;
            if (mg.Other is MgNGroundShockwave.GswMem wave) { wave.a = (AIM)s.WaveAim; wave.dep_agR = s.WaveAngle; }
        }

        private bool Draw(EffectItem ef, M2DrawBinder binder)
        {
            if (shot == null) return true;
            var pos = mg.getEffectPos(); ef.x = pos.x; ef.y = pos.y; mg.Ef = ef;
            if (!failedDraw)
            {
                try
                {
                    if (mg.Other is MgEnMissile.MispAssist) return MgEnMissile.MgDraw(mg, 0f);
                    if (customDraw != null) return customDraw(mg, 0f);
                    if (drawer is MgNGeneralBeam beam && mg.Mn != null) return beam.MgDrawArrowS(mg, 0f, true);
                    if (drawer != null && drawer is not MgNGeneralBeam) return drawer.draw(mg, 0f);
                }
                catch (Exception ex)
                {
                    failedDraw = true;
                    Plugin.Logger.LogWarning($"Enemy projectile {mg.kind} ({shot.DrawMethod}): {ex.Message}");
                }
            }
            {
                var mesh = ef.GetMesh("", 0xddffaf71u, BLEND.ADD);
                float pixels = mg.Mp.CLENB;
                float r = Mathf.Clamp(shot.Radius * pixels, 3f, 60f);
                if (shot.DeltaX != 0f || shot.DeltaY != 0f) mesh.Line(0f, 0f, shot.DeltaX * pixels, -shot.DeltaY * pixels, r);
                mesh.Circle(0f, 0f, r);
            }
            return true;
        }

        internal MagicItem Emitter => mg;
        internal EnemyShot Sample => shot;
        internal void Dispose()
        {
            if (EnemySync.BossRound) BossShotClashes.Forget(mg.id);
            mg.killEffect();
            mg.Ed?.destruct();
        }
    }
}
