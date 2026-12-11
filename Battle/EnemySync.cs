using System;
using System.Collections.Generic;
using System.Linq;
using CradleLoader;
using CradleLoader.API;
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
    private static readonly Queue<(int owner, EnemyFrame frame)> bossFrames = new();
    private static readonly Queue<(int source, EnemyContact kind, int serial, int tick, HitInfo hit, ContactMagic magic)> contacts = new();
    private static readonly Dictionary<(NelEnemy, int, NelAttackInfo), int> lastContact = new();
    private static readonly HashSet<string> loaded = new(StringComparer.OrdinalIgnoreCase);
    private static RoomSession room;
    private static int nextSerial, attackingPlayer = -1;
    private static bool creatingReplica;
    private static float bossScale;
    private static NelEnemyBoss bossReplica;

    internal static bool Enabled => room != null && room.Room.Settings.UsesEnemies;
    internal static bool BossRound => MatchFlow.CurrentRound?.IsBoss == true;
    internal static bool IsHost => room?.Room.IsHost == true;
    internal static bool ApplyingRemoteHit => attackingPlayer >= 0;
    /// <summary>Each machine's enemies go only for its own player; the others see them faded, and can still hit them.</summary>
    internal static bool Isolated => Enabled && !BossRound && room.Room.Settings.OnlyLocalEnemyTargets && room.Room.Settings.SpawnMode != EnemySpawnMode.StarterOnly;
    /// <summary>This machine spawns no enemies of its own: pure PvP, or a guest whose enemies all come from the host. Its battle point is staged.</summary>
    internal static bool Hollow => room != null && (!room.Room.Settings.UsesEnemies ||
        (BossRound || room.Room.Settings.SpawnMode == EnemySpawnMode.StarterOnly) && !room.Room.IsHost);
    /// <summary>The match is opening its battle point; the game's own ways to open one stay shut in a match.</summary>
    internal static bool Opening { get; private set; }
    internal static bool IsReplica(NelEnemy e) => e != null && (replicas.ContainsKey(e) ||
        (bossReplica != null && e is NelEnemyNested child && child.Parent == bossReplica));
    internal static int? Serial(NelEnemy e) => local.TryGetValue(e, out var s) ? s.Serial : null;
    internal static NelEnemy Find(int owner, int id) => remote.TryGetValue((owner, id), out var e) ? e : null;
    internal static bool IsOwner(NelEnemy e) => e != null && local.ContainsKey(e);

    internal static void Bind(RoomSession session)
    {
        room = session;
        bossScale = RoomRotation.EncounterScale(room.Room.Settings.SpawnMode, room.Room.Players.Count);
        room.EnemyReceived += Receive;
        room.ShotReceived += EnemyShots.Receive;
        room.EnemyEffectReceived += EnemyEffects.Receive;
        room.BossMistReceived += EnemyEffects.ReceiveMist;
        room.ContactReceived += ReceiveContact;
        CLAPI.Game.Callbacks.BattleWon += Won;
    }

    internal static void Clear()
    {
        if (room == null) return;
        room.EnemyReceived -= Receive;
        room.ShotReceived -= EnemyShots.Receive;
        room.EnemyEffectReceived -= EnemyEffects.Receive;
        room.BossMistReceived -= EnemyEffects.ReceiveMist;
        EnemyEffects.Clear();
        EnemyShots.Clear();
        BossShotClashes.Clear();
        room.ContactReceived -= ReceiveContact;
        CLAPI.Game.Callbacks.BattleWon -= Won;
        // Native nested movers keep a reference to their root, including during destruction.
        foreach (var key in remote.Keys.Where(k => remote[k] is NelEnemyNested).ToArray()) Remove(key);
        foreach (var key in remote.Keys.ToArray()) Remove(key);
        bossReplica = null;
        BossSync.Clear();
        room = null;
        nextSerial = 0;
        pending.Clear(); bossFrames.Clear(); contacts.Clear(); local.Clear(); bySerial.Clear(); loaded.Clear(); lastContact.Clear();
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
        if (enemy is NelNBoss_Nusi nusi)
            foreach (var childKey in remote.Keys.Where(k => remote[k] is NelEnemyNested child && child.Parent == nusi).ToArray())
                Remove(childKey);
        remote.Remove(key);
        replicas.Remove(enemy);
        BossSync.Forget(enemy);
        if (enemy == null || enemy.destructed) return;
        if (enemy is NelEnemyBoss boss) boss.Summoner?.FocusFixer?.Rem(boss);
        enemy.Mp?.removeMover(enemy);
        enemy.destruct();
    }

    internal static void Register(NelEnemy enemy, string key)
    {
        if (!Enabled || creatingReplica || (BossRound && !room.Room.IsHost) || enemy == null || local.ContainsKey(enemy)) return;
        var info = new Owned { Serial = ++nextSerial, Key = key };
        local.Add(enemy, info);
        bySerial.Add(info.Serial, enemy);
    }

    /// <summary>
    /// Every machine opens the battle point on the fight start, in every mode, for its flash, border and music.
    /// A machine that spawns no enemies opens it staged; the round's end closes it (<see cref="CloseEncounter"/>).
    /// </summary>
    internal static void OpenEncounter(PRNoel pr)
    {
        if (room == null || MatchFlow.Field is not RoomBattlefield field) return;
        Opening = true;
        try
        {
            // The simulator's battle is the file's own, opened by the simulator itself.
            if (field.Simulation)
            {
                SimBattle.OpenSummoner(pr, spawnEnemies: !Hollow);
                return;
            }
            bool none = Enabled && MatchFlow.CurrentRound?.Enemies?.Count == 0;
            if (none && !Hollow) room.EncounterCleared();
            var layer = pr.Mp.getLayer(field.Layer);
            if (layer?.getLabelPoint(field.Label) is not M2LpSummon point)
            {
                Plugin.Logger.LogWarning($"Battle point missing in {field.MapKey}: {field.Layer}/{field.Label} (layer unloaded: {layer?.unloaded}).");
                return;
            }
            bool spawns = !Hollow && !none;
            // The match shows its own result; the game's victory (flash, alert, rewards) stays out.
            CLAPI.Game.Battles.SetQuietVictory(point);
            if (CLAPI.Game.Battles.Open(point, spawns))
                Plugin.Logger.LogInfo($"Opened battle point {field.SummonerKey} ({(spawns ? "spawning" : "staged")}).");
            else
                Plugin.Logger.LogWarning($"Battle point {field.SummonerKey} did not open.");
        }
        finally { Opening = false; }
    }

    /// <summary>The round is decided: its fight ends here. A staged one would never end by itself.</summary>
    internal static void CloseEncounter()
    {
        if (MatchFlow.Field is not RoomBattlefield field || CLAPI.Game.Battles.Current is not M2LpSummon point) return;
        if (field.Simulation || point.Reader.key == field.SummonerKey) CLAPI.Game.Battles.Close();
    }

    internal static void Configure(SummonerPlayer summoner, List<SmnEnemyKind> kinds)
    {
        // CradleLoader empties a staged point's list itself.
        if (!Enabled || CLAPI.Game.Battles.IsStaged(summoner.Summoner)) return;
        if (BossRound && summoner.Summoner.key == MatchFlow.Field?.SummonerKey)
        {
            string boss = MatchFlow.Field.BossKey;
            BossBattle.Configure(summoner, kinds, boss, bossScale);
            return;
        }
        var settings = room.Room.Settings;
        // A simulation's enemies always come from its file.
        var list = MatchFlow.Field?.Simulation == true ? null : MatchFlow.CurrentRound?.Enemies;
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

    internal static void ScaleBossHealth(SummonerPlayer summoner, NelEnemy enemy)
    {
        if (!IsHostBossSummoner(summoner) || enemy is not NelEnemyBoss) return;
        enemy.hp = Mathf.CeilToInt(enemy.hp * bossScale);
        enemy.maxhp = Mathf.CeilToInt(enemy.maxhp * bossScale);
        Plugin.Logger.LogInfo($"Spawned {MatchFlow.Field.BossKey} with {enemy.maxhp} max HP.");
    }

    internal static bool IsHostBossSummoner(SummonerPlayer summoner) =>
        room?.Room.IsHost == true && IsBossSummoner(summoner.Summoner);

    internal static bool IsBossSummoner(EnemySummoner summoner) =>
        BossRound && summoner?.key == MatchFlow.Field?.SummonerKey;

    internal static int ScaleBossCount(int count) => Mathf.CeilToInt(count * bossScale);

    internal static void PublishMist(MistManager.MistKind kind, int amount, int x, int y, bool noExpand, bool merge)
    {
        // Mist from the Boss's body appears on a guest by itself; only a magic's has to be relayed.
        if (!BossRound || room?.Room.IsHost != true || !MatchFlow.Fighting || BossShotClashes.CurrentMagic == null) return;
        foreach (var pair in local)
        {
            if (pair.Key is not NelNBoss_Nusi nusi) continue;
            byte type = ReferenceEquals(kind, nusi.MKShotMist) ? (byte)1 :
                ReferenceEquals(kind, NelNBoss_Nusi.MkCharge) ? (byte)2 :
                ReferenceEquals(kind, nusi.MkBigRun) ? (byte)3 : (byte)0;
            if (type > 0)
                room.SendBossMist(new BossMist(MatchClock.Frame, pair.Value.Serial, type, amount, x, y, noExpand, merge));
            return;
        }
    }

    private static void Won(object _, BattleWonEventArgs e)
    {
        if (Enabled && !Hollow && e.Point?.Reader.key == MatchFlow.Field?.SummonerKey) room.EncounterCleared();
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

    private static void Receive(int source, EnemyFrame f)
    {
        if (BossRound) bossFrames.Enqueue((source, f));
        else pending[(source, f.Id)] = f;
    }

    private static void ReceiveContact(int source, EnemyContact kind, int serial, int tick, HitInfo hit, ContactMagic magic) =>
        contacts.Enqueue((source, kind, serial, tick, hit, magic));

    internal static void PlayBossFrame(PRNoel pr)
    {
        if (!Enabled || !BossRound) return;
        while (bossFrames.TryPeek(out var queued) && queued.frame.Tick <= MatchClock.Frame)
        {
            bossFrames.Dequeue();
            ApplyFrame((queued.owner, queued.frame.Id), queued.frame, pr);
        }
        EnemyShots.ApplyIncoming(pr);
    }

    internal static void Tick(PRNoel pr)
    {
        if (!Enabled) return;
        PlayBossFrame(pr);
        foreach (var item in pending)
            ApplyFrame(item.Key, item.Value, pr);
        pending.Clear();
        while (contacts.TryPeek(out var c) &&
            (!BossRound || c.kind == EnemyContact.HurtMonster || c.tick <= MatchClock.Frame))
        {
            contacts.Dequeue();
            if (!MatchFlow.Fighting) continue;
            if (c.kind == EnemyContact.HurtPlayer)
            {
                // Isolated enemies do not go for other players.
                if (!Isolated) MatchFlow.ReceiveEnemyHit(c.hit);
            }
            else if (bySerial.TryGetValue(c.serial, out var e) && e != null && !e.destructed && e.is_alive)
            {
                var atk = c.hit.Attack();
                M2PrSkill skill = null;
                bool wasCharged = false;
                if (BossRound)
                {
                    if (!MatchFlow.CanTarget(c.source) || !ShadowNoels.Instances.TryGetValue(c.source, out var source) || source.Noel == null)
                        continue;
                    c.magic.Assign(atk, source.Noel);
                    if (c.magic is ContactMagic.Shotgun or ContactMagic.ChargedShotgun)
                    {
                        skill = source.Noel.Skill;
                        wasCharged = skill.exploded_shotgun_maxcharged;
                        skill.exploded_shotgun_maxcharged = c.magic == ContactMagic.ChargedShotgun;
                    }
                }
                attackingPlayer = c.source;
                try { e.applyDamage(atk, true); }
                finally
                {
                    attackingPlayer = -1;
                    if (skill != null) skill.exploded_shotgun_maxcharged = wasCharged;
                }
            }
        }
        foreach (var pair in local.ToArray())
        {
            var e = pair.Key;
            var s = pair.Value;
            if (e == null || e.destructed)
            {
                room.SendEnemy(new EnemyFrame { Id = s.Serial, Tick = MatchClock.Frame, Gone = true });
                local.Remove(e); bySerial.Remove(s.Serial);
                continue;
            }
            if (e.Mp != pr.Mp || e.Anm == null) continue;
            string pose = PoseOf(e);
            bool bossPart = BossRound && BossBattle.IsBossPart(e);
            if (!bossPart && MatchClock.Frame % 3 != 0 && s.LastPose == pose && s.LastState == (int)e.state && s.LastFrame == e.Anm.cframe) continue;
            s.LastPose = pose; s.LastState = (int)e.state; s.LastFrame = e.Anm.cframe;
            var frame = new EnemyFrame { Id = s.Serial, Tick = MatchClock.Frame, Key = s.Key, X = e.x, Y = e.y, Hp = e.hp, Mp = e.mp,
                Target = e.AimPr is ShadowNoel other ? other.ID : e.AimPr == pr ? room.Room.LocalPlayer.Id : -1,
                MaxHp = e.maxhp, MaxMp = e.maxmp, Hidden = e.disappearing, PassThrough = e.throw_ray, Size = e.enlarge_level,
                Attribute = (int)e.nattr, Status = NoelStatus.Capture(e.Ser), Aim = (int)e.aim, State = s.LastState, Age = e.t,
                Pose = pose, Frame = s.LastFrame, Rotation = e.Anm.rotationR, Alpha = e.Anm.alpha };
            if (bossPart) BossSync.Capture(frame, e);
            room.SendEnemy(frame);
        }
        EnemyShots.Tick(pr, room);
        EnemyEffects.Tick(pr);
        if (room.Room.Settings.MainMode == GameMode.PvE && MatchFlow.Fighting && room.EncounterWon) room.PublishResult(RoundScore.Cleared);
    }

    private static string PoseOf(NelEnemy e) => e.Anm is EnemyAnimatorPxl p ? p.Anm.pose_title :
        e.Anm is EnemyAnimatorSpine spine ? spine.pose_title0_ : "";

    private static void ApplyFrame((int owner, int serial) key, EnemyFrame frame, PRNoel pr)
    {
        try { Apply(key, frame, pr); }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Enemy {frame.Key} #{key}: {ex.Message}"); }
    }

    private static void Apply((int owner, int serial) key, EnemyFrame f, PRNoel pr)
    {
        if (f.Gone) { Remove(key); return; }
        if (!remote.TryGetValue(key, out var e))
        {
            if (f.Parent > 0)
            {
                if (Find(key.owner, f.Parent) is not NelNBoss_Nusi root) return;
                e = BossBattle.FindPart(root, f.Part);
                if (e == null || e.destructed) return;
                remote[key] = e;
                replicas[e] = key;
            }
            else
            {
                if (!NDAT.getTypeAndId(f.Key).valid) return;
                bool isBoss = BossRound && f.Key == MatchFlow.Field.BossKey;
                if (isBoss && bossReplica != null) return;
                if (loaded.Add(f.Key)) NDAT.getResources(pr.NM2D, f.Key);
                creatingReplica = true;
                try
                {
                    e = NDAT.createByKey(pr.Mp, f.Key, $"CradleNoelsEnemy_{key.owner}_{key.serial}");
                    if (e == null) return;
                    remote[key] = e; replicas[e] = key;
                    pr.Mp.assignMover(e);
                    if (isBoss)
                    {
                        bossReplica = (NelEnemyBoss)e;
                        if (e is NelNBossSpider spider) spider.ConMgTrapShot.MgB.kill();
                    }
                }
                finally { creatingReplica = false; }
            }
            // The Boss keeps its own physics: its parts run their native code.
            if (f.Boss == null && e.getRigidbody() is Rigidbody2D body) body.bodyType = RigidbodyType2D.Kinematic;
        }
        if (e == null || e.destructed || e.Anm == null) return;
        if (f.Boss != null && e is NelEnemyBoss { Summoner: null } boss)
            BossBattle.AttachReplica(boss, MatchFlow.Field);
        PR target = f.Target == room.Room.LocalPlayer.Id ? pr :
            ShadowNoels.Instances.TryGetValue(f.Target, out var player) ? player.Noel : null;
        if (f.Boss != null)
        {
            BossSync.Apply(f, e, target);
            return;
        }
        if (e.getAI() is NAI ai) ai.AimPr = target;
        e.disappearing = f.Hidden; e.throw_ray = f.PassThrough; e.nattr = (ENATTR)f.Attribute;
        e.maxhp = f.MaxHp; e.maxmp = f.MaxMp;
        if (f.Size > 0f && e.enlarge_level != f.Size) e.fineEnlargeScale(f.Size);
        NoelStatus.Apply(e.Ser, f.Status); e.Anm.fineMaterialAppearance(e.Ser);
        e.setTo(f.X, f.Y);
        e.setAim((AIM)f.Aim);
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
        if (!MatchFlow.Fighting || MatchFlow.LocalDown || attack == null || pr == null ||
            !(ReferenceEquals(ShadowNoel.OwnerOf(attack), pr) || attack.AttackFrom == pr) || !FirstContact(e, -1, attack)) return 0;
        if (!replicas.TryGetValue(e, out var id)) return 0;
        room.SendContact(EnemyContact.HurtMonster, id.owner, id.serial, MatchFlow.DescribeHit(attack, pr, e),
            BossRound ? ContactMagicExtensions.Capture(attack.PublishMagic) : default);
        return 1;
    }

    internal static int StrikePuppet(NelEnemy e, ShadowNoel pr, NelAttackInfo attack)
    {
        if (Isolated || !local.TryGetValue(e, out var s) || !MatchFlow.Fighting || !MatchFlow.CanTarget(pr.ID) || !FirstContact(e, pr.ID, attack)) return 0;
        room.SendContact(EnemyContact.HurtPlayer, pr.ID, s.Serial, MatchFlow.DescribeHit(attack, e, pr));
        return 1;
    }
}
