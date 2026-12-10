using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using nel;
using nel.smnp;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

internal static class EnemySync
{
    private sealed class Owned
    {
        internal int Serial;
        internal string Key, LastPose;
        internal int LastState = -1, LastFrame = -1;
        internal bool Credited;
    }

    private static readonly Dictionary<NelEnemy, Owned> local = new();
    private static readonly Dictionary<(int owner, int serial), NelEnemy> remote = new();
    private static readonly Dictionary<NelEnemy, (int owner, int serial)> replicas = new();
    private static readonly Dictionary<int, NelEnemy> bySerial = new();
    private static readonly Dictionary<(int, int), EnemyFrame> pending = new();
    private static readonly Queue<(int source, EnemyContact kind, int serial, HitInfo hit)> contacts = new();
    private static readonly Dictionary<(NelEnemy, int, NelAttackInfo), int> lastContact = new();
    private static readonly HashSet<string> loaded = new(StringComparer.OrdinalIgnoreCase);
    private static RoomSession room;
    private static int nextSerial, attackingPlayer = -1;
    private static bool creatingReplica;

    internal static bool Enabled => room != null && room.Room.Settings.UsesEnemies;
    internal static bool Isolated => Enabled && room.Room.Settings.OnlyLocalEnemyTargets && room.Room.Settings.SpawnMode != EnemySpawnMode.StarterOnly;
    internal static bool IsReplica(NelEnemy e) => e != null && replicas.ContainsKey(e);
    internal static int? Serial(NelEnemy e) => local.TryGetValue(e, out var s) ? s.Serial : null;
    internal static NelEnemy Find(int owner, int id) => remote.TryGetValue((owner, id), out var e) ? e : null;
    internal static bool IsOwner(NelEnemy e) => e != null && local.ContainsKey(e);

    internal static void Bind(RoomSession session)
    {
        room = session;
        room.EnemyReceived += Receive;
        room.ShotReceived += EnemyShots.Receive;
        room.EnemyEffectReceived += EnemyEffects.Receive;
        room.ContactReceived += ReceiveContact;
    }

    internal static void Clear()
    {
        if (room == null) return;
        room.EnemyReceived -= Receive;
        room.ShotReceived -= EnemyShots.Receive;
        room.EnemyEffectReceived -= EnemyEffects.Receive;
        EnemyEffects.Clear();
        EnemyShots.Clear();
        room.ContactReceived -= ReceiveContact;
        foreach (var key in remote.Keys.ToArray()) Remove(key);
        room = null;
        nextSerial = 0;
        pending.Clear(); contacts.Clear(); local.Clear(); bySerial.Clear(); loaded.Clear(); lastContact.Clear();
    }

    internal static void Forget(int id)
    {
        EnemyShots.Forget(id);
        foreach (var key in remote.Keys.Where(k => k.owner == id).ToArray()) Remove(key);
        foreach (var key in pending.Keys.Where(k => k.Item1 == id).ToArray()) pending.Remove(key);
    }

    private static void Remove((int owner, int serial) key)
    {
        if (!remote.TryGetValue(key, out var enemy)) return;
        remote.Remove(key);
        replicas.Remove(enemy);
        if (enemy == null || enemy.destructed) return;
        enemy.Mp?.removeMover(enemy);
        enemy.destruct();
    }

    internal static void Register(NelEnemy enemy, string key)
    {
        if (!Enabled || creatingReplica || enemy == null || local.ContainsKey(enemy)) return;
        var info = new Owned { Serial = ++nextSerial, Key = key };
        local.Add(enemy, info);
        bySerial.Add(info.Serial, enemy);
    }

    internal static void OpenEncounter(PRNoel pr)
    {
        if (!Enabled || MatchFlow.Field is not RoomBattlefield field) return;
        if (room.Room.Settings.SpawnMode == EnemySpawnMode.StarterOnly && !room.Room.IsHost) return;
        if (MatchFlow.CurrentRound?.Enemies?.Count == 0) { room.EncounterCleared(); return; }
        if (pr.Mp.getLayer(field.Layer)?.getLabelPoint(field.Label) is M2LpSummon point && !point.Reader.isActive())
            point.openSummoner(null);
    }

    internal static void Configure(SummonerPlayer summoner, List<SmnEnemyKind> kinds)
    {
        if (!Enabled) return;
        var settings = room.Room.Settings;
        var list = MatchFlow.CurrentRound?.Enemies;
        if (list != null && summoner.Summoner.key == MatchFlow.Field?.SummonerKey)
        {
            kinds.Clear();
            foreach (var pair in list)
            {
                if (pair.Value <= 0 || !NDAT.getTypeAndId(pair.Key).valid) continue;
                if (loaded.Add(pair.Key)) NDAT.getResources(summoner.Lp.nM2D, pair.Key);
                kinds.Add(new SmnEnemyKind(pair.Key, pair.Value, 0, 0.5f, 1f, ""));
            }
        }
        int Count(int n) => RoomRotation.SpawnCount(settings.SpawnMode, n, room.Room.Players.Count, room.Room.IsHost);
        summoner.max_enemy_appear_whole = Math.Max(1, Count(summoner.max_enemy_appear_whole));
        foreach (var k in kinds) k.def_count = Count(k.def_count);
        kinds.RemoveAll(k => k.def_count <= 0);
    }

    internal static void Cleared(EnemySummoner summoner, bool defeated)
    {
        if (Enabled && defeated && summoner.key == MatchFlow.Field?.SummonerKey) room.EncounterCleared();
    }

    internal static PR Nearest(NelEnemy enemy)
    {
        PR best = ShadowNoels.LocalPlayer;
        if (best == null || best.Mp != enemy.Mp || !MatchFlow.CanTarget(room.Room.LocalPlayer.Id)) best = null;
        if (Isolated) return best;
        float Distance(PR candidate) => (candidate.x - enemy.x) * (candidate.x - enemy.x) + (candidate.y - enemy.y) * (candidate.y - enemy.y);
        float min = best == null ? float.MaxValue : Distance(best);
        foreach (var other in ShadowNoels.Instances.Values)
        {
            var pr = other.Noel;
            if (pr == null || pr.destructed || pr.Mp != enemy.Mp || !MatchFlow.CanTarget(other.ID)) continue;
            float d = Distance(pr);
            if (d < min) { min = d; best = pr; }
        }
        return best;
    }

    private static void Receive(int source, EnemyFrame f) => pending[(source, f.Id)] = f;
    private static void ReceiveContact(int source, EnemyContact kind, int target, int serial, HitInfo hit)
    {
        contacts.Enqueue((source, kind, serial, hit));
    }

    internal static void Tick(PRNoel pr)
    {
        if (!Enabled) return;
        foreach (var item in pending)
        {
            try { Apply(item.Key, item.Value, pr); }
            catch (Exception ex) { Plugin.Logger.LogWarning($"Enemy {item.Value.Key} #{item.Key}: {ex.Message}"); }
        }
        pending.Clear();
        while (contacts.TryDequeue(out var c))
        {
            if (Isolated || !MatchFlow.Fighting) continue;
            if (c.kind == EnemyContact.HurtPlayer) MatchFlow.ReceiveEnemyHit(c.hit);
            else if (bySerial.TryGetValue(c.serial, out var e) && e != null && !e.destructed && e.is_alive)
            {
                var atk = c.hit.Attack();
                attackingPlayer = c.source;
                try { e.applyDamage(atk, true); }
                finally { attackingPlayer = -1; }
            }
        }
        foreach (var pair in local.ToArray())
        {
            var e = pair.Key;
            var s = pair.Value;
            if (e == null || e.destructed)
            {
                room.SendEnemy(new EnemyFrame { Id = s.Serial, Gone = true });
                local.Remove(e); bySerial.Remove(s.Serial);
                continue;
            }
            if (e.Mp != pr.Mp || e.Anm == null) continue;
            string pose = PoseOf(e);
            if (MatchClock.Frame % 3 != 0 && s.LastPose == pose && s.LastState == (int)e.state && s.LastFrame == e.Anm.cframe) continue;
            s.LastPose = pose; s.LastState = (int)e.state; s.LastFrame = e.Anm.cframe;
            room.SendEnemy(new EnemyFrame { Id = s.Serial, Key = s.Key, X = e.x, Y = e.y, Hp = e.hp, Mp = e.mp,
                Target = e.AimPr is ShadowNoel other ? other.ID : e.AimPr == pr ? room.Room.LocalPlayer.Id : -1,
                MaxHp = e.maxhp, MaxMp = e.maxmp, Hidden = e.disappearing, PassThrough = e.throw_ray, Size = e.enlarge_level,
                Attribute = (int)e.nattr, Status = NoelStatus.Capture(e.Ser), Aim = (int)e.aim, State = s.LastState, Age = e.t,
                Pose = pose, Frame = s.LastFrame, Rotation = e.Anm.rotationR, Alpha = e.Anm.alpha });
        }
        EnemyShots.Tick(pr, room);
        EnemyEffects.Tick(pr);
        if (room.Room.Settings.MainMode == GameMode.PvE && MatchFlow.Fighting && room.EncounterWon) room.PublishResult(RoundScore.Cleared);
    }

    private static string PoseOf(NelEnemy e) => e.Anm is EnemyAnimatorPxl p ? p.Anm.pose_title :
        e.Anm is EnemyAnimatorSpine spine ? spine.pose_title0_ : "";

    private static void Apply((int owner, int serial) key, EnemyFrame f, PRNoel pr)
    {
        if (f.Gone) { Remove(key); return; }
        if (!remote.TryGetValue(key, out var e))
        {
            if (!NDAT.getTypeAndId(f.Key).valid) return;
            if (loaded.Add(f.Key)) NDAT.getResources(pr.NM2D, f.Key);
            creatingReplica = true;
            try
            {
                e = NDAT.createByKey(pr.Mp, f.Key, $"CradleNoelsEnemy_{key.owner}_{key.serial}");
                if (e == null) return;
                remote[key] = e; replicas[e] = key;
                pr.Mp.assignMover(e);
            }
            finally { creatingReplica = false; }
            if (e.getRigidbody() is Rigidbody2D body) body.bodyType = RigidbodyType2D.Kinematic;
        }
        if (e == null || e.destructed || e.Anm == null) return;
        if (e.getAI() is NAI ai) ai.AimPr = f.Target == room.Room.LocalPlayer.Id ? pr :
            ShadowNoels.Instances.TryGetValue(f.Target, out var player) ? player.Noel : null;
        e.disappearing = f.Hidden; e.throw_ray = f.PassThrough; e.nattr = (ENATTR)f.Attribute;
        e.maxhp = f.MaxHp; e.maxmp = f.MaxMp;
        if (f.Size > 0f && e.enlarge_level != f.Size) e.fineEnlargeScale(f.Size);
        NoelStatus.Apply(e.Ser, f.Status); e.Anm.fineMaterialAppearance(e.Ser);
        e.setTo(f.X, f.Y); e.setAim((AIM)f.Aim);
        e.hp = f.Hp; e.mp = f.Mp; e.state = (NelEnemy.STATE)f.State; e.t = f.Age;
        if (f.Pose.Length > 0 && PoseOf(e) != f.Pose) e.Anm.setPose(f.Pose);
        if (f.Frame >= 0 && f.Frame < e.Anm.totalframe && e.Anm.cframe != f.Frame) e.Anm.animReset(f.Frame);
        e.Anm.rotationR = f.Rotation;
        e.Anm.alpha = Mathf.Clamp01(f.Alpha) * (Isolated ? 0.4f : 1f);
    }

    internal static void Credit(NelEnemy e, NelAttackInfo atk, bool wasAlive)
    {
        if (!wasAlive || e.is_alive || !local.TryGetValue(e, out var s) || s.Credited) return;
        s.Credited = true;
        if (attackingPlayer >= 0) room.MonsterDefeated(attackingPlayer);
        else if (atk != null && (ReferenceEquals(ShadowNoel.OwnerOf(atk), ShadowNoels.LocalPlayer) || atk.AttackFrom == ShadowNoels.LocalPlayer)) room.MonsterDefeated(room.Room.LocalPlayer.Id);
    }

    private static bool FirstContact(NelEnemy enemy, int player, NelAttackInfo attack)
    {
        var key = (enemy, player, attack);
        if (lastContact.TryGetValue(key, out int tick) && MatchClock.Frame - tick < 12) return false;
        lastContact[key] = MatchClock.Frame;
        return true;
    }

    internal static int StrikeReplica(NelEnemy e, NelAttackInfo attack)
    {
        var pr = ShadowNoels.LocalPlayer;
        if (Isolated || !MatchFlow.Fighting || MatchFlow.LocalDown || attack == null || pr == null ||
            !(ReferenceEquals(ShadowNoel.OwnerOf(attack), pr) || attack.AttackFrom == pr) || !FirstContact(e, -1, attack)) return 0;
        var id = replicas[e];
        room.SendContact(EnemyContact.HurtMonster, id.owner, id.serial, MatchFlow.DescribeHit(attack, pr, e));
        return 1;
    }

    internal static int StrikePuppet(NelEnemy e, ShadowNoel pr, NelAttackInfo attack)
    {
        if (Isolated || !local.TryGetValue(e, out var s) || !MatchFlow.Fighting || !MatchFlow.CanTarget(pr.ID) || !FirstContact(e, pr.ID, attack)) return 0;
        room.SendContact(EnemyContact.HurtPlayer, pr.ID, s.Serial, MatchFlow.DescribeHit(attack, e, pr));
        return 1;
    }
}
