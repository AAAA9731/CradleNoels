using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CradleNoels.Host;
using CradleNoels.Room;
using LiteNetLib;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

// Poll on the title thread. Only the host accepts roster/rule changes; client requests carry no player ID.
internal sealed class RoomSession : IDisposable
{
    private readonly NetManager net;
    private readonly HostRoomSettings host;
    private readonly RoomWireCatalog catalog;
    private readonly Dictionary<NetPeer, RoomPlayer> members = new();
    private readonly Random random = new();
    private readonly NetDataWriter writer = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private long nextSettingsCheck;
    private byte[] lastSettings;
    private string presetPath;
    private NetPeer server;
    private int nextId = 1;
    // In-match state: one encoder for what we send, one decoder per remote sender, and who reported their world loaded.
    private readonly NoelSnapshotEncoder encoder = new();
    private readonly Dictionary<int, NoelSnapshotDecoder> decoders = new();
    private readonly HashSet<int> loaded = new();
    private readonly NetDataWriter poseWriter = new();
    private bool rosterDirty, profileDirty, gotRoster, gotSettings, disposed;

    private RoomSession(HostRoomSettings host, RoomWireCatalog catalog)
    {
        this.host = host;
        this.catalog = catalog;
        var listener = new EventBasedNetListener();
        net = new NetManager(listener) { AutoRecycle = true };
        listener.ConnectionRequestEvent += Accept;
        listener.PeerConnectedEvent += Connected;
        listener.PeerDisconnectedEvent += Disconnected;
        listener.NetworkReceiveEvent += Receive;
        listener.NetworkLatencyUpdateEvent += (peer, ping) =>
        {
            if (host?.ShouldKickForPing(ping) == true && members.ContainsKey(peer)) Remove(peer, RoomEnd.Ping);
        };
    }

    internal RoomViewModel Room { get; private set; }
    internal bool InRoom => Room != null && (host != null || (gotRoster && gotSettings));
    internal RoomEnd End { get; private set; }
    internal int Port => net.LocalPort;
    internal event Action RulesUpdated;
    /// <summary>A remote player's state arrived (sender id, the decoder's live snapshot).</summary>
    internal event Action<int, Shadow.NoelSnapshot> PoseReceived;
    /// <summary>The host started the countdown (countdown seconds, round seconds). Raised on clients only.</summary>
    internal event Action<int, int> BeginReceived;
    /// <summary>The local player was hit by another player (attacker id, health damage, magic damage). The victim's own machine applies it.</summary>
    internal event Action<int, int, int> HitReceived;

    internal static RoomSession OpenHost(HostRoomSettings settings, RoomWireCatalog catalog = null, string presetPath = null)
    {
        var s = new RoomSession(settings, catalog ?? new RoomWireCatalog());
        s.presetPath = presetPath ?? Path.Combine(CradleLoader.CLAPI.Paths.ConfigDir, "CradleNoels", "room.json");
        try
        {
            if (!s.net.Start(settings.Port)) throw new IOException("Could not bind the room port.");
            var room = new RoomViewModel(true, settings);
            if (File.Exists(s.presetPath))
            {
                try { MatchConfiguration.Decode(File.ReadAllBytes(s.presetPath)).Apply(room.Settings, s.catalog, restorePreset: true); }
                catch (Exception ex)
                {
                    Plugin.Logger?.LogWarning("Loading room configuration: " + ex.Message);
                    room.ConfigStatus = Localization.CradleNoelsText.cradlenoels_config_load_failed;
                }
            }
            s.BindRoom(room);
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    internal static RoomSession Join(string address, int port, string password, RoomWireCatalog catalog = null)
    {
        var s = new RoomSession(null, catalog ?? new RoomWireCatalog());
        try
        {
            if (!s.net.Start()) throw new IOException("Could not open a client socket.");
            var login = new NetDataWriter();
            login.Put(RoomWire.Protocol);
            login.Put(password);
            s.server = s.net.Connect(address, port, login) ?? throw new IOException("Could not connect to the host.");
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    private void BindRoom(RoomViewModel room)
    {
        Room = room;
        room.LocalPlayer.PropertyChanged += LocalProfileChanged;
        room.KickRequested += Kick;
        room.NextFactionRequested += NextLocalFaction;
        room.ReadyRequested += RequestReady;
        if (host != null)
        {
            InitializeMember(room.LocalPlayer);
            RefreshFactions();
            room.Settings.PropertyChanged += FactionRulesChanged;
        }
        room.StartRequested += StartMatch;
    }

    private void InitializeMember(RoomPlayer player)
    {
        player.RandomBackground = random.Next(0x1000000);
        player.PreferredFaction = player.Id % Room.Settings.FactionCount + 1;
    }

    private void FactionRulesChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RoomMatchSettings.MainMode) && e.PropertyName != nameof(RoomMatchSettings.FactionCount)
            && e.PropertyName != nameof(RoomMatchSettings.Assignment)) return;
        nextSettingsCheck = 0;
        RefreshFactions();
    }

    private void RefreshFactions()
    {
        if (Room.Started) return;
        var settings = Room.Settings;
        var players = Room.Players;
        if (settings.UsesFactions && settings.Assignment == FactionAssignment.Random)
        {
            // Shuffle players once, then deal them cyclically from a random faction.
            var order = players.ToArray();
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            long start = random.Next(settings.FactionCount);
            for (int i = 0; i < order.Length; i++)
                order[i].Faction = (int)((start + i) % settings.FactionCount) + 1;
        }
        else
        {
            foreach (var player in players)
            {
                player.PreferredFaction = Math.Min(player.PreferredFaction, settings.FactionCount);
                player.Faction = settings.UsesFactions ? player.PreferredFaction : 0;
            }
        }
        rosterDirty = true;
    }

    private void NextLocalFaction()
    {
        if (!InRoom || !Room.LocalPlayer.CanChooseFaction) return;
        if (host != null) { NextFaction(Room.LocalPlayer); return; }
        writer.Reset();
        writer.Put((byte)RoomMessage.NextFaction);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void NextFaction(RoomPlayer player)
    {
        var settings = Room.Settings;
        if (Room.Started || !settings.UsesFactions || settings.Assignment != FactionAssignment.PlayerChoice) return;
        player.PreferredFaction = player.Faction % settings.FactionCount + 1;
        player.Faction = player.PreferredFaction;
        rosterDirty = true;
    }

    private void LocalProfileChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RoomPlayer.Nickname) && e.PropertyName != nameof(RoomPlayer.SkinIndex)
            && e.PropertyName != nameof(RoomPlayer.NicknameBackground)) return;
        if (host == null) profileDirty = true;
        else rosterDirty = true;
    }

    private void Accept(ConnectionRequest request)
    {
        if (host == null || Room.Started) { request.Reject(new[] { (byte)RoomEnd.Started }); return; }
        var data = request.Data;
        if (!data.TryGetString(out string protocol) || protocol != RoomWire.Protocol)
            request.Reject(new[] { (byte)RoomEnd.Version });
        else if (!data.TryGetString(out string password) || password != host.Password || data.AvailableBytes != 0)
            request.Reject(new[] { (byte)RoomEnd.Password });
        else request.Accept();
    }

    private void Connected(NetPeer peer)
    {
        if (host == null) return;
        if (Room.Started) { peer.Disconnect(new[] { (byte)RoomEnd.Started }); return; }
        var player = new RoomPlayer(nextId++, false, false, true);
        members.Add(peer, player);
        InitializeMember(player);
        Room.Players.Add(player);
        RefreshFactions();
        writer.Reset();
        writer.Put((byte)RoomMessage.Welcome);
        writer.Put(player.Id);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
        RoomWire.WriteSettings(writer, Room.Settings);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
        rosterDirty = true;
    }

    private void Disconnected(NetPeer peer, DisconnectInfo info)
    {
        if (host != null)
        {
            Forget(peer);
            return;
        }
        if (peer != server || End != RoomEnd.None) return;
        var data = info.AdditionalData;
        var reason = data?.AvailableBytes == 1 ? (RoomEnd)data.GetByte() : RoomEnd.None;
        End = reason != RoomEnd.None && Enum.IsDefined(typeof(RoomEnd), reason) ? reason
            : info.Reason == DisconnectReason.RemoteConnectionClose ? RoomEnd.Closed : RoomEnd.Lost;
    }

    private void Receive(NetPeer peer, NetPacketReader data, byte channel, DeliveryMethod method)
    {
        if (End != RoomEnd.None) return;
        try
        {
            var kind = (RoomMessage)data.GetByte();
            if (kind >= RoomMessage.Pose)
            {
                ReceiveMatch(peer, kind, data);
                return;
            }
            if (host != null)
            {
                if (!members.TryGetValue(peer, out var sender) || Room.Started) return;
                switch (kind)
                {
                    case RoomMessage.Profile:
                        var profile = RoomWire.ReadProfile(data);
                        RoomWire.CheckEnd(data);
                        sender.Nickname = profile.Name;
                        sender.SkinIndex = profile.Skin;
                        sender.NicknameBackground = profile.Background;
                        break;
                    case RoomMessage.NextFaction:
                        RoomWire.CheckEnd(data);
                        NextFaction(sender);
                        break;
                    case RoomMessage.Ready:
                        bool ready = data.GetBool();
                        RoomWire.CheckEnd(data);
                        Room.SetReady(sender, ready);
                        break;
                    default: throw new InvalidDataException();
                }
                rosterDirty = true;
                return;
            }
            if (peer != server) return;
            switch (kind)
            {
                case RoomMessage.Welcome when Room == null:
                    int id = data.GetInt();
                    RoomWire.CheckEnd(data);
                    if (id <= 0) throw new InvalidDataException();
                    BindRoom(new RoomViewModel(false, localId: id));
                    break;
                case RoomMessage.Settings when Room != null:
                    RoomWire.ReadSettings(data, Room.Settings, catalog);
                    gotSettings = true;
                    RulesUpdated?.Invoke();
                    break;
                case RoomMessage.Start when InRoom && !Room.Started:
                    MatchConfiguration.Decode(data.GetRemainingBytes()).Apply(Room.Settings, catalog);
                    Room.MarkStarted();
                    RulesUpdated?.Invoke();
                    break;
                case RoomMessage.Roster when Room != null:
                    RoomWire.ReadRoster(data, Room);
                    gotRoster = true;
                    break;
                default: throw new InvalidDataException();
            }
        }
        catch (Exception e)
        {
            Plugin.Logger?.LogDebug("Invalid room data: " + e.Message);
            if (host != null) Remove(peer, RoomEnd.Version);
            else End = RoomEnd.Version;
        }
    }

    private void ReceiveMatch(NetPeer peer, RoomMessage kind, NetPacketReader data)
    {
        if (Room == null || !Room.Started) return;
        if (host != null)
        {
            if (!members.TryGetValue(peer, out var sender)) return;
            switch (kind)
            {
                case RoomMessage.Pose:
                    data.GetUShort(); // The sender's claim is ignored: the id comes from the connection.
                    var payload = data.GetRemainingBytes();
                    DecodePose(sender.Id, payload);
                    poseWriter.Reset();
                    poseWriter.Put((byte)RoomMessage.Pose);
                    poseWriter.Put((ushort)sender.Id);
                    poseWriter.Put(payload);
                    foreach (var other in members.Keys)
                        if (other != peer) other.Send(poseWriter, DeliveryMethod.Sequenced);
                    break;
                case RoomMessage.Loaded:
                    RoomWire.CheckEnd(data);
                    loaded.Add(sender.Id);
                    break;
                case RoomMessage.Hit:
                    int target = data.GetUShort();
                    short hp = data.GetShort(), mp = data.GetShort();
                    RoomWire.CheckEnd(data);
                    if (target == Room.LocalPlayer.Id) HitReceived?.Invoke(sender.Id, hp, mp);
                    else ForwardHit(target, sender.Id, hp, mp);
                    break;
                default: throw new InvalidDataException();
            }
            return;
        }
        if (peer != server) return;
        switch (kind)
        {
            case RoomMessage.Pose:
                int id = data.GetUShort();
                if (id != Room.LocalPlayer.Id) DecodePose(id, data.GetRemainingBytes());
                break;
            case RoomMessage.Begin:
                int countdown = data.GetByte();
                int seconds = data.GetUShort();
                RoomWire.CheckEnd(data);
                BeginReceived?.Invoke(countdown, seconds);
                break;
            case RoomMessage.Hit:
                int attacker = data.GetUShort();
                short hitHp = data.GetShort(), hitMp = data.GetShort();
                RoomWire.CheckEnd(data);
                HitReceived?.Invoke(attacker, hitHp, hitMp);
                break;
            default: throw new InvalidDataException();
        }
    }

    private void DecodePose(int id, byte[] payload)
    {
        if (!decoders.TryGetValue(id, out var decoder)) decoders[id] = decoder = new NoelSnapshotDecoder();
        if (decoder.Read(new NetDataReader(payload))) PoseReceived?.Invoke(id, decoder.Current);
    }

    /// <summary>Sends the local player's state to everyone; only what changed since the last packet is written. Call about 20 times a second.</summary>
    internal void SendPose(Shadow.NoelSnapshot snapshot)
    {
        if (disposed || Room == null || !Room.Started || End != RoomEnd.None || (host == null && server == null)) return;
        poseWriter.Reset();
        poseWriter.Put((byte)RoomMessage.Pose);
        poseWriter.Put((ushort)Room.LocalPlayer.Id);
        if (!encoder.Write(poseWriter, snapshot, clock.Elapsed.TotalSeconds)) return;
        if (host != null) foreach (var peer in members.Keys) peer.Send(poseWriter, DeliveryMethod.Sequenced);
        else server.Send(poseWriter, DeliveryMethod.Sequenced);
    }

    /// <summary>Tells a player that the local player hit them. Reliable; the host passes a client's hit on to its target.</summary>
    internal void SendHit(int target, int hp, int mp)
    {
        if (disposed || Room == null || !Room.Started || End != RoomEnd.None) return;
        if (host != null) { ForwardHit(target, Room.LocalPlayer.Id, hp, mp); return; }
        if (server == null) return;
        writer.Reset();
        writer.Put((byte)RoomMessage.Hit);
        writer.Put((ushort)target);
        writer.Put(ClampDamage(hp));
        writer.Put(ClampDamage(mp));
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void ForwardHit(int target, int from, int hp, int mp)
    {
        var peer = members.FirstOrDefault(pair => pair.Value.Id == target).Key;
        if (peer == null) return;
        writer.Reset();
        writer.Put((byte)RoomMessage.Hit);
        writer.Put((ushort)from);
        writer.Put(ClampDamage(hp));
        writer.Put(ClampDamage(mp));
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private static short ClampDamage(int value) => (short)Math.Max(0, Math.Min(9999, value));

    /// <summary>The local world is ready: the battle map is loaded and the player stands at the spawn.</summary>
    internal void MarkLoaded()
    {
        if (host != null) { loaded.Add(Room.LocalPlayer.Id); return; }
        writer.Reset();
        writer.Put((byte)RoomMessage.Loaded);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host only: whether every player in the room has reported being loaded.</summary>
    internal bool AllLoaded => host != null && Room.Players.All(p => loaded.Contains(p.Id));

    /// <summary>Host only: tells every client to start the countdown. The host starts its own at the same moment.</summary>
    internal void SendBegin(int countdownSeconds, int roundSeconds)
    {
        if (host == null) return;
        writer.Reset();
        writer.Put((byte)RoomMessage.Begin);
        writer.Put((byte)countdownSeconds);
        writer.Put((ushort)roundSeconds);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void Kick(RoomPlayer player)
    {
        var peer = members.FirstOrDefault(pair => pair.Value == player).Key;
        if (peer != null) Remove(peer, RoomEnd.Kicked);
    }

    private void Remove(NetPeer peer, RoomEnd reason)
    {
        Forget(peer);
        peer.Disconnect(new[] { (byte)reason });
    }

    private void Forget(NetPeer peer)
    {
        if (!members.TryGetValue(peer, out var player)) return;
        members.Remove(peer);
        loaded.Remove(player.Id);
        decoders.Remove(player.Id);
        Room.Players.Remove(player);
        RefreshFactions();
        rosterDirty = true;
    }

    private void RequestReady(bool value)
    {
        if (host != null || !InRoom || Room.Started) return;
        SendProfile();
        writer.Reset();
        writer.Put((byte)RoomMessage.Ready);
        writer.Put(value);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void SendProfile()
    {
        if (!profileDirty) return;
        writer.Reset();
        writer.Put((byte)RoomMessage.Profile);
        RoomWire.WriteProfile(writer, Room.LocalPlayer);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
        profileDirty = false;
    }

    private void StartMatch()
    {
        if (host == null || Room.Started || !Room.AllReady) return;
        byte[] bytes = MatchConfiguration.Encode(Room.Settings);
        try { MatchConfiguration.Save(presetPath, bytes); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Logger?.LogWarning("Saving room configuration: " + ex.Message);
            Room.ConfigStatus = Localization.CradleNoelsText.cradlenoels_config_save_failed;
            return;
        }

        // Deliver the final roster first. Only the JSON packet commits the start on clients.
        RoomWire.WriteRoster(writer, Room);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        writer.Reset();
        writer.Put((byte)RoomMessage.Start);
        writer.Put(bytes);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        rosterDirty = false;
        Room.ConfigStatus = "";
        Room.MarkStarted();
    }

    private void BroadcastRules()
    {
        RoomWire.WriteSettings(writer, Room.Settings);
        if (lastSettings != null && writer.AsReadOnlySpan().SequenceEqual(lastSettings)) return;
        lastSettings = writer.CopyData();
        // LiteNetLib may already know a peer whose connected callback has not been polled.
        // Only initialized members can receive snapshots after their ordered Welcome packet.
        foreach (var peer in members.Keys) peer.Send(lastSettings, DeliveryMethod.ReliableOrdered);
    }

    internal void Poll()
    {
        if (disposed) return;
        net.PollEvents();
        if (host == null)
        {
            if (InRoom && End == RoomEnd.None && !Room.Started) SendProfile();
            return;
        }
        if (members.Count == 0) return;
        // Reuse a buffer and compare at 5 Hz so all nested list edits coalesce into one reliable update.
        if (!Room.Started && clock.ElapsedMilliseconds >= nextSettingsCheck)
        {
            nextSettingsCheck = clock.ElapsedMilliseconds + 200;
            BroadcastRules();
        }
        if (rosterDirty)
        {
            RoomWire.WriteRoster(writer, Room);
            foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
            rosterDirty = false;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (Room != null)
        {
            Room.LocalPlayer.PropertyChanged -= LocalProfileChanged;
            Room.KickRequested -= Kick;
            Room.Settings.PropertyChanged -= FactionRulesChanged;
            Room.NextFactionRequested -= NextLocalFaction;
            Room.ReadyRequested -= RequestReady;
            Room.StartRequested -= StartMatch;
        }
        net.Stop();
        members.Clear();
    }
}
