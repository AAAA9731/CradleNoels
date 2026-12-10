using System;
using System.IO;
using LiteNetLib.Utils;
using nel;

namespace CradleNoels.Network;

internal sealed class EnemyFrame
{
    internal int Id, Hp, Mp, Aim, State, Frame;
    internal float X, Y, Age, Rotation, Alpha;
    internal bool Gone, Hidden, PassThrough;
    internal int Attribute, MaxHp, MaxMp, Target = -1;
    internal float Size = 1f;
    internal NoelStatus[] Status = Array.Empty<NoelStatus>();
    internal string Key, Pose;

    internal void Write(NetDataWriter w)
    {
        w.Put(Id); w.Put(Gone);
        if (Gone) return;
        w.Put(Key); w.Put(X); w.Put(Y); w.Put(Hp); w.Put(Mp); w.Put(Aim); w.Put(State); w.Put(Age);
        w.Put(Pose ?? ""); w.Put(Frame); w.Put(Rotation); w.Put(Alpha);
        w.Put(Hidden); w.Put(PassThrough); w.Put(Attribute); w.Put(MaxHp); w.Put(MaxMp); w.Put(Target); w.Put(Size); NoelStatus.Write(w, Status);
    }

    internal static EnemyFrame Read(NetDataReader r)
    {
        var f = new EnemyFrame { Id = r.GetInt(), Gone = r.GetBool() };
        if (f.Id <= 0) throw new InvalidDataException();
        if (!f.Gone)
        {
            f.Key = r.GetString(80); f.X = r.GetFloat(); f.Y = r.GetFloat(); f.Hp = r.GetInt(); f.Mp = r.GetInt();
            f.Aim = r.GetInt(); f.State = r.GetInt(); f.Age = r.GetFloat(); f.Pose = r.GetString(128);
            f.Frame = r.GetInt(); f.Rotation = r.GetFloat(); f.Alpha = r.GetFloat();
            f.Hidden = r.GetBool(); f.PassThrough = r.GetBool(); f.Attribute = r.GetInt(); f.MaxHp = r.GetInt(); f.MaxMp = r.GetInt();
            f.Target = r.GetInt(); f.Size = MagicEvent.Value(r); f.Status = NoelStatus.Read(r);
            if (f.Key.Length == 0 || !float.IsFinite(f.X) || !float.IsFinite(f.Y) || !float.IsFinite(f.Age) ||
                !float.IsFinite(f.Alpha) || !float.IsFinite(f.Rotation) || f.Aim < 0 || f.Aim > 8) throw new InvalidDataException();
        }
        RoomWire.CheckEnd(r);
        return f;
    }
}

internal enum EnemyContact : byte { HurtMonster, HurtPlayer }

internal sealed partial class RoomSession
{
    internal event Action<int, EnemyFrame> EnemyReceived;
    internal event Action<int, EnemyShot> ShotReceived;
    internal event Action<int, int, MagicEvent> EnemyEffectReceived;
    internal void SendEnemyEffect(int projectile, MagicEvent fx) => Share(RoomMessage.EnemyEffect, w => { w.Put(projectile); fx.Write(w); });
    internal void SendShot(EnemyShot shot) => Share(RoomMessage.EnemyShot, shot.Write);
    internal event Action<int, EnemyContact, int, int, HitInfo> ContactReceived;
    private readonly System.Collections.Generic.HashSet<int> cleared = new();

    internal void SendEnemy(EnemyFrame f) => Share(RoomMessage.Enemy, f.Write);
    internal void SendContact(EnemyContact kind, int target, int enemy, HitInfo hit) => Share(RoomMessage.EnemyImpact, w =>
    {
        w.Put((byte)kind); w.Put(target); w.Put(enemy); hit.Write(w);
    });

    internal void EncounterCleared()
    {
        cleared.Add(Room.LocalPlayer.Id);
        if (host == null) Share(RoomMessage.EncounterClear, _ => { });
    }

    internal bool EncounterWon => Room.IsHost && (Room.Settings.SpawnMode == EnemySpawnMode.StarterOnly
        ? cleared.Contains(Room.LocalPlayer.Id) : System.Linq.Enumerable.All(Room.Players, p => cleared.Contains(p.Id)));

    private void ReadEnemyMessage(int source, RoomMessage kind, NetDataReader data)
    {
        if (kind == RoomMessage.Enemy) EnemyReceived?.Invoke(source, EnemyFrame.Read(data));
        else if (kind == RoomMessage.EnemyShot) ShotReceived?.Invoke(source, EnemyShot.Read(data));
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
            int target = data.GetInt(), enemy = data.GetInt();
            var hit = HitInfo.Read(data);
            RoomWire.CheckEnd(data);
            if (contact > EnemyContact.HurtPlayer || enemy <= 0) throw new InvalidDataException();
            if (target == Room.LocalPlayer.Id) ContactReceived?.Invoke(source, contact, target, enemy, hit);
        }
    }
}
