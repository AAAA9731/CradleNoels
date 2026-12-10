using System;
using System.IO;
using System.Linq;
using LiteNetLib.Utils;
using nel;

namespace CradleNoels.Network;

internal sealed class EnemyFrame
{
    internal int Id, Tick, Hp, Mp, Aim, State, Frame, Parent;
    internal byte Part;
    internal BossData Boss;
    internal float X, Y, Age, Rotation, Alpha;
    internal bool Gone, Hidden, PassThrough;
    internal int Attribute, MaxHp, MaxMp, Target = -1;
    internal float Size = 1f;
    internal NoelStatus[] Status = Array.Empty<NoelStatus>();
    internal string Key, Pose;

    internal void Write(NetDataWriter w)
    {
        w.Put(Id); w.Put(Tick); w.Put(Gone);
        if (Gone) return;
        w.Put(Key); w.Put(X); w.Put(Y); w.Put(Hp); w.Put(Mp); w.Put(Aim); w.Put(State); w.Put(Age);
        w.Put(Pose ?? ""); w.Put(Frame); w.Put(Rotation); w.Put(Alpha);
        w.Put(Hidden); w.Put(PassThrough); w.Put(Attribute); w.Put(MaxHp); w.Put(MaxMp); w.Put(Target); w.Put(Size); NoelStatus.Write(w, Status);
        w.Put(Parent);
        if (Parent > 0) w.Put(Part);
        w.Put(Boss != null);
        Boss?.Write(w);
    }

    internal static EnemyFrame Read(NetDataReader r)
    {
        var f = new EnemyFrame { Id = r.GetInt(), Tick = r.GetInt(), Gone = r.GetBool() };
        if (f.Id <= 0 || f.Tick < 0) throw new InvalidDataException();
        if (!f.Gone)
        {
            f.Key = r.GetString(80); f.X = r.GetFloat(); f.Y = r.GetFloat(); f.Hp = r.GetInt(); f.Mp = r.GetInt();
            f.Aim = r.GetInt(); f.State = r.GetInt(); f.Age = r.GetFloat(); f.Pose = r.GetString(128);
            f.Frame = r.GetInt(); f.Rotation = r.GetFloat(); f.Alpha = r.GetFloat();
            f.Hidden = r.GetBool(); f.PassThrough = r.GetBool(); f.Attribute = r.GetInt(); f.MaxHp = r.GetInt(); f.MaxMp = r.GetInt();
            f.Target = r.GetInt(); f.Size = MagicEvent.Value(r); f.Status = NoelStatus.Read(r);
            f.Parent = r.GetInt();
            if (f.Parent > 0) f.Part = r.GetByte();
            if (r.GetBool()) f.Boss = BossData.Read(r);
            if (f.Key.Length == 0 || !float.IsFinite(f.X) || !float.IsFinite(f.Y) || !float.IsFinite(f.Age) ||
                !float.IsFinite(f.Alpha) || !float.IsFinite(f.Rotation) || f.Aim < 0 || f.Aim > 8 ||
                f.Parent < 0 || f.Part > 5 || (f.Parent > 0 && f.Parent == f.Id)) throw new InvalidDataException();
        }
        RoomWire.CheckEnd(r);
        return f;
    }
}

internal enum EnemyContact : byte { HurtMonster, HurtPlayer }

internal readonly struct BossMist
{
    internal readonly int Tick, Caster;
    private readonly int amount, x, y;
    private readonly byte type;
    private readonly bool noExpand, merge;

    internal BossMist(int tick, int caster, byte type, int amount, int x, int y, bool noExpand, bool merge)
    {
        Tick = tick; Caster = caster; this.type = type;
        this.amount = amount; this.x = x; this.y = y;
        this.noExpand = noExpand; this.merge = merge;
    }

    internal void Write(NetDataWriter w)
    {
        w.Put(Tick); w.Put(Caster); w.Put(type); w.Put(amount); w.Put(x); w.Put(y); w.Put(noExpand); w.Put(merge);
    }

    internal static BossMist Read(NetDataReader r)
    {
        int tick = r.GetInt(), actor = r.GetInt();
        byte type = r.GetByte();
        if (tick < 0 || actor < 1 || type is < 1 or > 3) throw new InvalidDataException();
        var mist = new BossMist(tick, actor, type, r.GetInt(), r.GetInt(), r.GetInt(), r.GetBool(), r.GetBool());
        RoomWire.CheckEnd(r);
        return mist;
    }

    internal void Apply(NelNBoss_Nusi boss, MistManager manager)
    {
        var kind = type == 1 ? boss.MKShotMist : type == 2 ? NelNBoss_Nusi.MkCharge : boss.MkBigRun;
        manager.addMistGenerator(kind, amount, x, y, noExpand, merge);
    }
}

internal enum ContactMagic : byte { None, Magic, Normal, Burst, Shotgun, ChargedShotgun }

internal static class ContactMagicExtensions
{
    internal static ContactMagic Capture(MagicItem magic)
    {
        if (magic == null) return ContactMagic.None;
        if (magic.kind == MGKIND.PR_BURST) return ContactMagic.Burst;
        if (magic.isPlayerShotgun(out _, out _, out bool charged)) return charged ? ContactMagic.ChargedShotgun : ContactMagic.Shotgun;
        return magic.is_normal_attack ? ContactMagic.Normal : ContactMagic.Magic;
    }

    internal static void Assign(this ContactMagic magic, NelAttackInfo attack, PR caster)
    {
        attack.Caster = caster;
        attack.AttackFrom = caster;
        if (magic == ContactMagic.None) return;
        attack.PublishMagic = new MagicItem(caster.NM2D.MGC)
        {
            Caster = caster,
            kind = magic switch
            {
                ContactMagic.Burst => MGKIND.PR_BURST,
                ContactMagic.Shotgun or ContactMagic.ChargedShotgun => MGKIND.PR_SHOTGUN,
                _ => MGKIND.BASIC_SHOT
            },
            is_normal_attack = magic is ContactMagic.Normal or ContactMagic.Shotgun or ContactMagic.ChargedShotgun
        };
    }
}

internal sealed partial class RoomSession
{
    internal event Action<int, EnemyFrame> EnemyReceived;
    internal event Action<int, EnemyShot> ShotReceived;
    internal event Action<int, int, MagicEvent> EnemyEffectReceived;
    internal event Action<int, BossMist> BossMistReceived;
    internal void SendEnemyEffect(int projectile, MagicEvent fx) => Share(RoomMessage.EnemyEffect, w => { w.Put(projectile); fx.Write(w); });
    internal void SendShot(EnemyShot shot) => Share(RoomMessage.EnemyShot, shot.Write);
    internal void SendBossShotClash(int shot, int slot, int tick, BossShotRay ray) => Share(RoomMessage.BossShotClash, w =>
    {
        w.Put(shot); w.Put(slot); w.Put(tick); ray.Write(w);
    });
    internal void SendBossMist(BossMist mist) => Share(RoomMessage.BossMist, mist.Write);
    internal event Action<int, EnemyContact, int, int, HitInfo, ContactMagic> ContactReceived;
    private readonly System.Collections.Generic.HashSet<int> cleared = new();

    internal void SendEnemy(EnemyFrame f) => Share(RoomMessage.Enemy, f.Write);
    internal void SendContact(EnemyContact kind, int target, int enemy, HitInfo hit, ContactMagic magic = default) => Share(RoomMessage.EnemyImpact, w =>
    {
        w.Put((byte)kind); w.Put(target); w.Put(enemy); w.Put(MatchClock.Frame); hit.Write(w); w.Put((byte)magic);
    });

    internal void EncounterCleared()
    {
        cleared.Add(Room.LocalPlayer.Id);
        if (host == null) Share(RoomMessage.EncounterClear, _ => { });
    }

    internal bool EncounterWon => Room.IsHost && (EnemySync.BossRound || Room.Settings.SpawnMode == EnemySpawnMode.StarterOnly
        ? cleared.Contains(Room.LocalPlayer.Id) : Room.Players.All(p => cleared.Contains(p.Id)));

    private void ReadEnemyMessage(int source, RoomMessage kind, NetDataReader data)
    {
        if (kind == RoomMessage.Enemy) EnemyReceived?.Invoke(source, EnemyFrame.Read(data));
        else if (kind == RoomMessage.EnemyShot) ShotReceived?.Invoke(source, EnemyShot.Read(data));
        else if (kind == RoomMessage.BossMist)
        {
            if (!EnemySync.BossRound || Room.IsHost || !Room.Players.Any(p => p.Id == source && p.IsHost)) return;
            BossMistReceived?.Invoke(source, BossMist.Read(data));
        }
        else if (kind == RoomMessage.EnemyEffect)
        {
            int projectile = data.GetInt();
            var fx = MagicEvent.Read(data, enemyEffect: true); RoomWire.CheckEnd(data);
            if (fx.Action is not (MagicAction.ActorParticle or MagicAction.ActorStop)) throw new InvalidDataException();
            EnemyEffectReceived?.Invoke(source, projectile, fx);
        }
        else if (kind == RoomMessage.EncounterClear) { RoomWire.CheckEnd(data); cleared.Add(source); }
        else
        {
            var contact = (EnemyContact)data.GetByte();
            int target = data.GetInt(), enemy = data.GetInt(), tick = data.GetInt();
            var hit = HitInfo.Read(data);
            var magic = (ContactMagic)data.GetByte();
            RoomWire.CheckEnd(data);
            if (contact > EnemyContact.HurtPlayer || enemy <= 0 || tick < 0 || magic > ContactMagic.ChargedShotgun) throw new InvalidDataException();
            if (EnemySync.BossRound && (Room.IsHost ? contact != EnemyContact.HurtMonster : contact != EnemyContact.HurtPlayer)) return;
            if (target == Room.LocalPlayer.Id) ContactReceived?.Invoke(source, contact, enemy, tick, hit, magic);
        }
    }
}
