using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LiteNetLib;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

// Battle simulator: the host publishes a map file during a match and every guest confirms it is ready.
// Each host confirmation is a new revision; a round change closes the simulator on both sides.
internal struct SimPoint { public short X, Y; }

internal sealed class SimStartInfo
{
    public byte[] File;
    public int Danger;
    public uint Weather, Seed;
    public SimPoint Spawn;
}

internal sealed partial class RoomSession
{
    private const int MaxSimFile = 60000;
    private bool simOpen;
    private int simRevision;
    private byte[] simFile;
    private HashSet<int> simReady = new();
    // Set when the battle starts (StartSim or SimStart) and cleared when the round ends.
    private bool simBattleStarted;

    /// <summary>Whether the host has confirmed a simulator configuration.</summary>
    internal bool SimOpen => simOpen;
    /// <summary>Grows each time the host confirms a configuration.</summary>
    internal int SimRevision => simRevision;
    /// <summary>Guests that are ready for the current revision.</summary>
    internal IReadOnlyCollection<int> SimReady => simReady;
    /// <summary>The simulator state or the roster changed (both sides).</summary>
    internal event Action SimChanged;
    /// <summary>Guest: the file bytes and their revision.</summary>
    internal event Action<byte[], int> SimFileReceived;
    /// <summary>The simulator started (both sides).</summary>
    internal event Action<SimStartInfo> SimStarted;
    /// <summary>Host: the simulator is open and every guest is ready for it (true when alone).</summary>
    internal bool AllSimReady => host != null && simOpen && members.Values.All(p => simReady.Contains(p.Id));

    private bool InSimMatch => Room != null && Room.Started && End == RoomEnd.None && !disposed;

    /// <summary>The simulation room is started but no battle has begun: the rules can still change and guests can choose factions.</summary>
    internal bool SimLobby => Room != null && Room.Started && Room.Settings.IsSimulation && !simBattleStarted && !Sealed;

    /// <summary>Host: publishes a map file and starts a new revision. Guests ask for the file themselves.</summary>
    internal void OpenSim(byte[] file)
    {
        if (host == null || !InSimMatch) return;
        if (file == null || file.Length > MaxSimFile) throw new ArgumentException("Simulator file is missing or too large.", nameof(file));
        simFile = file;
        simOpen = true;
        simRevision++;
        simReady.Clear();
        PublishSimState();
        SimChanged?.Invoke();
    }

    /// <summary>Host: closes the simulator.</summary>
    internal void CloseSim()
    {
        if (host == null || !simOpen || !InSimMatch) return;
        simOpen = false;
        simFile = null;
        simReady.Clear();
        PublishSimState();
        SimChanged?.Invoke();
    }

    /// <summary>Host: starts the simulator on every machine. A player with a point in spawns starts there, everyone else at the fallback.</summary>
    internal void StartSim(int danger, uint weather, uint seed, SimPoint fallback, IReadOnlyDictionary<int, SimPoint> spawns)
    {
        if (danger < 0) throw new ArgumentOutOfRangeException(nameof(danger));
        if (!AllSimReady || !InSimMatch) return;
        // The rules go out before the battle. A change made just now refuses this start: everyone must confirm again.
        if (BroadcastRules() && members.Count > 0)
        {
            RulesChangedInSimLobby();
            return;
        }
        // The roster carries the factions chosen in the lobby; it arrives before SimStart.
        RoomWire.WriteRoster(writer, Room);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        rosterDirty = false;
        PublishChat(ChatKind.Started);
        simBattleStarted = true;
        Room.SimLobby = SimLobby;
        RefreshScoreSides();
        foreach (var pair in members)
        {
            var point = spawns.TryGetValue(pair.Value.Id, out var own) ? own : fallback;
            writer.Reset();
            MatchHeader(writer, RoomMessage.SimStart);
            writer.Put(danger);
            writer.Put(weather);
            writer.Put(seed);
            writer.Put(point.X);
            writer.Put(point.Y);
            writer.Put((ushort)simFile.Length);
            writer.Put(simFile);
            pair.Key.Send(writer, DeliveryMethod.ReliableOrdered);
        }
        var self = spawns.TryGetValue(Room.LocalPlayer.Id, out var mine) ? mine : fallback;
        SimStarted?.Invoke(new SimStartInfo { File = simFile, Danger = danger, Weather = weather, Seed = seed, Spawn = self });
    }

    /// <summary>Guest: asks the host for the open revision's file. The bytes arrive through SimFileReceived.</summary>
    internal void RequestSimFile()
    {
        if (host != null || server == null || !InSimMatch) return;
        writer.Reset();
        MatchHeader(writer, RoomMessage.SimRequest);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Guest: marks this machine ready or not ready for the current revision.</summary>
    internal void SetSimReady(bool ready)
    {
        if (host != null || server == null || !InSimMatch || !simOpen) return;
        writer.Reset();
        MatchHeader(writer, RoomMessage.SimReady);
        writer.Put(simRevision);
        writer.Put(ready);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    // The round is over, so the simulator belonged to it. Both sides run this from RoundTransition.
    private void ResetSim()
    {
        simBattleStarted = false;
        Room.SimLobby = SimLobby;
        if (!simOpen && simReady.Count == 0) return;
        simOpen = false;
        simFile = null;
        simReady.Clear();
        SimChanged?.Invoke();
    }

    // A player left: drop their ready mark and tell the others.
    private void ForgetSim(int id)
    {
        simReady.Remove(id);
        PublishSimState();
        SimChanged?.Invoke();
    }

    private void WriteSimState()
    {
        writer.Reset();
        MatchHeader(writer, RoomMessage.SimState);
        writer.Put(simOpen);
        writer.Put(simRevision);
        writer.Put(simReady.Count);
        foreach (int id in simReady) writer.Put((ushort)id);
    }

    private void PublishSimState()
    {
        if (host == null || !InSimMatch) return;
        WriteSimState();
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    // A guest that has loaded its world gets the current state, so it starts in sync.
    private void SendSimState(NetPeer peer)
    {
        WriteSimState();
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    // Host: answers a guest's request with the open revision only.
    private void SendSimFile(NetPeer peer)
    {
        if (!simOpen || simFile == null) return;
        writer.Reset();
        MatchHeader(writer, RoomMessage.SimFile);
        writer.Put(simRevision);
        writer.Put((ushort)simFile.Length);
        writer.Put(simFile);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    // Host: a stale or closed revision is ignored. Everyone still gets the current state back.
    private void ReceiveSimReady(int id, NetDataReader data)
    {
        int revision = data.GetInt();
        bool ready = data.GetBool();
        RoomWire.CheckEnd(data);
        if (simOpen && revision == simRevision)
        {
            if (ready) simReady.Add(id);
            else simReady.Remove(id);
            SimChanged?.Invoke();
        }
        PublishSimState();
    }

    private void ReceiveSimState(NetDataReader data)
    {
        bool open = data.GetBool();
        int revision = data.GetInt();
        int count = data.GetInt();
        if (revision < 0 || count < 0 || count > data.AvailableBytes / 2) throw new InvalidDataException("Invalid simulator state.");
        var ready = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            if (!ready.Add(data.GetUShort())) throw new InvalidDataException("Duplicate simulator ready ID.");
        }
        RoomWire.CheckEnd(data);
        simOpen = open;
        simRevision = revision;
        simReady = ready;
        SimChanged?.Invoke();
    }

    private void ReceiveSimFile(NetDataReader data)
    {
        int revision = data.GetInt();
        int length = data.GetUShort();
        var bytes = data.GetRemainingBytes();
        if (length > MaxSimFile || bytes.Length != length) throw new InvalidDataException("Invalid simulator file.");
        SimFileReceived?.Invoke(bytes, revision);
    }

    private void ReceiveSimStart(NetDataReader data)
    {
        int danger = data.GetInt();
        uint weather = data.GetUInt(), seed = data.GetUInt();
        var spawn = new SimPoint { X = data.GetShort(), Y = data.GetShort() };
        int length = data.GetUShort();
        var bytes = data.GetRemainingBytes();
        if (danger < 0 || length > MaxSimFile || bytes.Length != length) throw new InvalidDataException("Invalid simulator start.");
        simBattleStarted = true;
        Room.SimLobby = SimLobby;
        RefreshScoreSides();
        SimStarted?.Invoke(new SimStartInfo { File = bytes, Danger = danger, Weather = weather, Seed = seed, Spawn = spawn });
    }

    // Scoring uses the factions the players have in the room right now.
    private void RefreshScoreSides()
    {
        foreach (var p in Room.Players)
            if (CurrentScore.Players.TryGetValue(p.Id, out var score)) score.Side = p.Faction;
            // Joined after the lobby's round was set up.
            else CurrentScore.Players[p.Id] = new PlayerScore { Id = p.Id, Side = p.Faction, Name = p.Nickname };
    }

    // A rules change in the simulation lobby: nobody is confirmed for the simulator any more.
    private void RulesChangedInSimLobby()
    {
        if (!SimLobby) return;
        simReady.Clear();
        PublishSimState();
        SimChanged?.Invoke();
    }
}
