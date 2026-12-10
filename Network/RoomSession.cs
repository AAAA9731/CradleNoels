using CradleNoels.Room.Map;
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
internal sealed partial class RoomSession : IDisposable
{
    private const long JoinTimeoutMs = 10000;
    private readonly NetManager net;
    private readonly HostRoomSettings host;
    private readonly RoomWireCatalog catalog;
    private readonly string mods;
    private readonly Dictionary<NetPeer, RoomPlayer> members = new();
    private readonly HashSet<NetPeer> pendingResult = new();
    internal bool ResultDelivered => pendingResult.Count == 0;
    internal int ResultFrame { get; private set; }
    private readonly Random random = new();
    private readonly NetDataWriter writer = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private long nextSettingsCheck;
    private byte[] lastSettings;
    private string presetPath;
    private NetPeer server;
    private int nextId = 1;
    internal string RoomId { get; private set; }

    internal void LogRoom(string message)
    {
        string side = host != null ? "Host" : "Client";
        string stage = Room?.Started == true ? $"Round {RoundIndex + 1}" : "Lobby";
        Plugin.Logger?.LogInfo($"[Room {RoomId ?? "-"}][{side} #{Room?.LocalPlayer.Id}][{stage}] {Clean(message, 1024)}");
    }

    // In-match state: one encoder for what we send, one decoder per remote sender, and who reported their world loaded.
    private readonly NoelSnapshotEncoder encoder = new();
    private readonly Dictionary<int, NoelSnapshotDecoder> decoders = new();
    private readonly HashSet<int> loaded = new();
    private readonly NetDataWriter poseWriter = new();
    private bool rosterDirty, profileDirty, gotRoster, gotSettings, disposed;

    private RoomSession(HostRoomSettings host, RoomWireCatalog catalog, string mods)
    {
        this.host = host;
        this.catalog = catalog;
        this.mods = mods ?? ModList.Digest;
        var listener = new EventBasedNetListener();
        net = new NetManager(listener) { AutoRecycle = true };
        listener.ConnectionRequestEvent += Accept;
        listener.PeerConnectedEvent += Connected;
        listener.PeerDisconnectedEvent += Disconnected;
        listener.NetworkReceiveEvent += Receive;
        RoundTransition += ResetSim;
        listener.NetworkLatencyUpdateEvent += (peer, ping) =>
        {
            if (host?.ShouldKickForPing(ping) == true && members.ContainsKey(peer)) Remove(peer, RoomEnd.Ping);
        };
    }

    internal RoomViewModel Room { get; private set; }
    internal bool InRoom => Room != null && (host != null || (gotRoster && gotSettings));
    internal RoomEnd End { get; private set; }
    internal bool HostLeftAlone => host != null && End == RoomEnd.Closed;
    internal int Port => net.LocalPort;
    internal event Action RulesUpdated;
    /// <summary>A remote player's state arrived (sender id, the decoder's live snapshot).</summary>
    internal event Action<int, Shadow.NoelSnapshot> PoseReceived;
    /// <summary>The host started the countdown (countdown seconds, round seconds). Raised on clients only.</summary>
    internal event Action<int, int> BeginReceived;
    /// <summary>The local player was hit by another player (attacker id, the hit). The victim's own machine applies it.</summary>
    internal event Action<int, HitInfo> HitReceived;
    /// <summary>A number popped up on another player (their id, health and magic change, the counter's style): to show on their puppet.</summary>
    internal event Action<int, int, int, int> DamageReceived;
    /// <summary>Another player did something with their magic (their id, the step).</summary>
    internal event Action<int, MagicEvent> MagicReceived;
    internal event Action<int> ClockReceived, KnockoutReceived, ResultReceived;
    internal event Action<int, int, int> RescueCompleted;
    internal event Action<int, LifeState, int, int, int> LifeReceived;

    internal static RoomSession OpenHost(HostRoomSettings settings, RoomWireCatalog catalog = null, string presetPath = null, string mods = null)
    {
        var s = new RoomSession(settings, catalog ?? new RoomWireCatalog(), mods);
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
            s.RoomId = Guid.NewGuid().ToString("N");
            s.BindRoom(room);
            s.LogRoom($"Created room on port {s.Port}.");
            return s;
        }
        catch { s.Dispose(); throw; }
    }

    internal static RoomSession Join(string address, int port, string password, RoomWireCatalog catalog = null, string mods = null)
    {
        var s = new RoomSession(null, catalog ?? new RoomWireCatalog(), mods);
        try
        {
            if (!s.net.Start()) throw new IOException("Could not open a client socket.");
            var login = new NetDataWriter();
            login.Put(RoomWire.Protocol);
            login.Put(password);
            login.Put(s.mods);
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
        room.SimulationRequested += StartSimulation;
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
        if (Room.Started && !SimLobby) return;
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
                player.Faction = settings.FreeForAll ? player.Id + 1 : settings.UsesFactions ? player.PreferredFaction : 0;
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
        if ((Room.Started && !SimLobby) || !settings.UsesFactions || settings.Assignment != FactionAssignment.PlayerChoice) return;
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
        if (End != RoomEnd.None) { request.Reject(new[] { (byte)RoomEnd.Closed }); return; }
        if (host == null || (Room.Started && !SimLobby)) { request.Reject(new[] { (byte)RoomEnd.Started }); return; }
        var data = request.Data;
        if (!data.TryGetString(out string protocol) || protocol != RoomWire.Protocol)
            request.Reject(new[] { (byte)RoomEnd.Version });
        else if (!data.TryGetString(out string password) || password != host.Password)
            request.Reject(new[] { (byte)RoomEnd.Password });
        else if (!data.TryGetString(out string digest) || digest != mods || data.AvailableBytes != 0)
        {
            LogRoom("Refused a client with a different mod list.");
            request.Reject(new[] { (byte)RoomEnd.ModMismatch });
        }
        else request.Accept();
    }

    private void Connected(NetPeer peer)
    {
        if (host == null) return;
        if (End != RoomEnd.None) { peer.Disconnect(new[] { (byte)RoomEnd.Closed }); return; }
        if (Room.Started && !SimLobby) { peer.Disconnect(new[] { (byte)RoomEnd.Started }); return; }
        var player = new RoomPlayer(nextId++, false, false, true);
        members.Add(peer, player);
        InitializeMember(player);
        Room.Players.Add(player);
        RefreshFactions();
        writer.Reset();
        writer.Put((byte)RoomMessage.Welcome);
        writer.Put(player.Id);
        writer.Put(RoomId);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
        RoomWire.WriteSettings(writer, Room.Settings);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
        foreach (var line in Chat) { line.Write(writer); peer.Send(writer, DeliveryMethod.ReliableOrdered); }
        rosterDirty = true;
        // Joined during the simulation lobby: taken there once their name and skin are known.
        if (Room.Started) arriving.Add(peer);
    }

    // Sends a late joiner into the running simulation, the same way everyone else got there.
    private void BringIn(NetPeer peer)
    {
        RoomWire.WriteRoster(writer, Room);
        foreach (var member in members.Keys) member.Send(writer, DeliveryMethod.ReliableOrdered);
        writer.Reset();
        // The receiver starts a series, which advances the epoch by one to the current one.
        writer.Put((byte)RoomMessage.Start); writer.Put(epoch - 1);
        writer.Put(MatchConfiguration.Encode(Room.Settings));
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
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
        bool sent = reason != RoomEnd.None && Enum.IsDefined(typeof(RoomEnd), reason);
        if (!sent && !InRoom && (info.Reason == DisconnectReason.ConnectionFailed || info.Reason == DisconnectReason.Timeout)) End = RoomEnd.Timeout;
        else End = sent ? reason
            : info.Reason == DisconnectReason.RemoteConnectionClose ? RoomEnd.Closed : RoomEnd.Lost;
    }

    private void Receive(NetPeer peer, NetPacketReader data, byte channel, DeliveryMethod method)
    {
        if (End != RoomEnd.None) return;
        try
        {
            var kind = (RoomMessage)data.GetByte();
            if (kind == RoomMessage.Chat) { ReceiveChat(peer, data); return; }
            if (kind >= RoomMessage.Pose)
            {
                ReceiveMatch(peer, kind, data);
                return;
            }
            if (host != null)
            {
                // In the simulation lobby guests may still choose their faction; nothing else changes after start.
                if (!members.TryGetValue(peer, out var sender) || (Room.Started && (!SimLobby ||
                    (kind != RoomMessage.NextFaction && !(kind == RoomMessage.Profile && arriving.Contains(peer)))))) return;
                switch (kind)
                {
                    case RoomMessage.Profile:
                        var profile = RoomWire.ReadProfile(data);
                        RoomWire.CheckEnd(data);
                        sender.Nickname = profile.Name;
                        sender.SkinIndex = profile.Skin;
                        sender.NicknameBackground = profile.Background;
                        if (introduced.Add(sender.Id)) PublishChat(ChatKind.Joined, sender);
                        if (arriving.Remove(peer)) BringIn(peer);
                        break;
                    case RoomMessage.NextFaction:
                        RoomWire.CheckEnd(data);
                        NextFaction(sender);
                        break;
                    case RoomMessage.Ready:
                        bool ready = data.GetBool();
                        RoomWire.CheckEnd(data);
                        if (sender.Ready != ready) LogRoom($"Player #{sender.Id} is {(ready ? "ready" : "not ready")}.");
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
                    string roomId = data.GetString(32);
                    RoomWire.CheckEnd(data);
                    if (!Guid.TryParseExact(roomId, "N", out _)) throw new InvalidDataException("Invalid room ID.");
                    RoomId = roomId;
                    if (id <= 0) throw new InvalidDataException();
                    BindRoom(new RoomViewModel(false, localId: id));
                    profileDirty = true;
                    LogRoom("Connected to room.");
                    break;
                case RoomMessage.Settings when Room != null:
                    RoomWire.ReadSettings(data, Room.Settings, catalog);
                    gotSettings = true;
                    RulesUpdated?.Invoke();
                    break;
                case RoomMessage.Start when InRoom && !Room.Started:
                    epoch = data.GetInt();
                    MatchConfiguration.Decode(data.GetRemainingBytes()).Apply(Room.Settings, catalog);
                    StartSeries();
                    RulesUpdated?.Invoke();
                    break;
                case RoomMessage.Roster when Room != null:
                    RoomWire.ReadRoster(data, Room);
                    gotRoster = true;
                    SimChanged?.Invoke();
                    break;
                default: throw new InvalidDataException();
            }
        }
        // Game and UI code runs inside the handlers: its failures are not the sender's, who stays connected.
        catch (Exception e) when (e is NullReferenceException or UnityEngine.MissingReferenceException)
        {
            Plugin.Logger?.LogError($"Handling room data: {e}");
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
        if (Room == null || !Room.Started || data.GetInt() != epoch) return;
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
                    MatchHeader(poseWriter, RoomMessage.Pose);
                    poseWriter.Put((ushort)sender.Id);
                    poseWriter.Put(payload);
                    foreach (var other in members.Keys)
                        if (other != peer) other.Send(poseWriter, DeliveryMethod.Sequenced);
                    break;
                case RoomMessage.Continue:
                    RoomWire.CheckEnd(data);
                    if (History.Count > RoundIndex) MarkRoundReady(sender.Id);
                    break;
                case RoomMessage.AppliedHit:
                    int sourceId = data.GetInt(); bool lethal = data.GetBool();
                    RoomWire.CheckEnd(data);
                    CurrentScore.Hit(sender.Id, sourceId, MatchClock.Frame, lethal);
                    break;
                case RoomMessage.ResultAck:
                    ReadCredits(data, pendingResult.Remove(peer));
                    break;
                case RoomMessage.Knockout:
                    RoomWire.CheckEnd(data);
                    KnockoutReceived?.Invoke(sender.Id);
                    break;
                case RoomMessage.RescueDone:
                    int casualty = data.GetUShort(), ticket = data.GetInt();
                    RoomWire.CheckEnd(data);
                    RescueCompleted?.Invoke(sender.Id, casualty, ticket);
                    break;
                case RoomMessage.Loaded:
                    RoomWire.CheckEnd(data);
                    loaded.Add(sender.Id);
                    SendSimState(peer);
                    break;
                case RoomMessage.SimRequest:
                    RoomWire.CheckEnd(data);
                    SendSimFile(peer);
                    break;
                case RoomMessage.SimReady:
                    ReceiveSimReady(sender.Id, data);
                    break;
                case RoomMessage.BossShotClash:
                    data.GetUShort();
                    int shot = data.GetInt(), slot = data.GetInt(), tick = data.GetInt();
                    var attack = BossShotRay.Read(data);
                    RoomWire.CheckEnd(data);
                    BossShotClashes.Receive(sender.Id, shot, slot, tick, attack);
                    break;
                case RoomMessage.Hit:
                    int target = data.GetUShort();
                    var hit = HitInfo.Read(data);
                    RoomWire.CheckEnd(data);
                    DeliverHit(sender.Id, target, hit);
                    break;
                case RoomMessage.Enemy:
                case RoomMessage.EnemyEffect:
                case RoomMessage.EnemyShot:
                case RoomMessage.EnemyImpact:
                case RoomMessage.EncounterClear:
                case RoomMessage.Damage:
                case RoomMessage.Magic:
                    data.GetUShort(); // The sender's claim is ignored: the id comes from the connection.
                    if (EnemySync.BossRound && kind is RoomMessage.Enemy or RoomMessage.EnemyEffect or RoomMessage.EnemyShot or RoomMessage.EncounterClear)
                        break;
                    var body = data.GetRemainingBytes();
                    Receive(sender.Id, kind, body);
                    if (EnemySync.BossRound && kind == RoomMessage.EnemyImpact) break;
                    writer.Reset();
                    MatchHeader(writer, kind);
                    writer.Put((ushort)sender.Id);
                    writer.Put(body);
                    foreach (var other in members.Keys)
                        if (other != peer) other.Send(writer, DeliveryMethod.ReliableOrdered);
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
            case RoomMessage.Clock:
                int tick = data.GetInt();
                RoomWire.CheckEnd(data);
                ClockReceived?.Invoke(tick);
                break;
            case RoomMessage.Life:
                int casualtyId = data.GetUShort();
                var life = (LifeState)data.GetByte();
                int helper = data.GetInt(), until = data.GetInt(), token = data.GetInt();
                RoomWire.CheckEnd(data);
                if (life > LifeState.Out) throw new InvalidDataException();
                LifeReceived?.Invoke(casualtyId, life, helper, until, token);
                break;
            case RoomMessage.Result:
                int winner = data.GetInt(), finalFrame = data.GetInt();
                RoomWire.CheckEnd(data);
                if (finalFrame < 0) throw new InvalidDataException();
                Sealed = true; ResultFrame = finalFrame;
                ClockReceived?.Invoke(finalFrame);
                CurrentScore.Winner = winner;
                break;
            case RoomMessage.Score:
                var score = RoundScore.Read(data);
                RoomWire.CheckEnd(data);
                FinishScore(score);
                break;
            case RoomMessage.Continue:
                int readyId = data.GetInt();
                RoomWire.CheckEnd(data);
                if (History.Count > RoundIndex) MarkRoundReady(readyId);
                break;
            case RoomMessage.SimState:
                ReceiveSimState(data);
                break;
            case RoomMessage.SimFile:
                ReceiveSimFile(data);
                break;
            case RoomMessage.SimStart:
                ReceiveSimStart(data);
                break;
            case RoomMessage.SimEnd:
                RoomWire.CheckEnd(data);
                if (!Room.Settings.IsSimulation) throw new InvalidDataException("Simulation end outside simulation mode.");
                LeaveSimulation();
                break;
            case RoomMessage.Advance:
                RoomWire.CheckEnd(data);
                AdvanceRound();
                break;
            case RoomMessage.Begin:
                int countdown = data.GetByte();
                int seconds = data.GetUShort();
                RoomWire.CheckEnd(data);
                BeginReceived?.Invoke(countdown, seconds);
                break;
            case RoomMessage.Hit:
                int attacker = data.GetUShort();
                var taken = HitInfo.Read(data);
                RoomWire.CheckEnd(data);
                HitReceived?.Invoke(attacker, taken);
                break;
            case RoomMessage.Enemy:
            case RoomMessage.EnemyEffect:
            case RoomMessage.EnemyShot:
            case RoomMessage.BossMist:
            case RoomMessage.EnemyImpact:
            case RoomMessage.EncounterClear:
            case RoomMessage.Damage:
            case RoomMessage.Magic:
                int source = data.GetUShort();
                if (source != Room.LocalPlayer.Id) Receive(source, kind, data.GetRemainingBytes());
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
        MatchHeader(poseWriter, RoomMessage.Pose);
        poseWriter.Put((ushort)Room.LocalPlayer.Id);
        if (!encoder.Write(poseWriter, snapshot, clock.Elapsed.TotalSeconds)) return;
        if (host != null) foreach (var peer in members.Keys) peer.Send(poseWriter, DeliveryMethod.Sequenced);
        else server.Send(poseWriter, DeliveryMethod.Sequenced);
    }

    /// <summary>Tells a player that the local player hit them. Reliable; the host passes a client's hit on to its target.</summary>
    internal void SendHit(int target, HitInfo hit)
    {
        if (disposed || Room == null || !Room.Started || End != RoomEnd.None) return;
        if (host != null) { DeliverHit(Room.LocalPlayer.Id, target, hit); return; }
        if (server == null) return;
        writer.Reset();
        MatchHeader(writer, RoomMessage.Hit);
        writer.Put((ushort)target);
        hit.Write(writer);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void Receive(int id, RoomMessage kind, byte[] body)
    {
        var data = new NetDataReader(body);
        if (kind is RoomMessage.EnemyEffect or RoomMessage.EnemyShot or RoomMessage.Enemy or RoomMessage.EnemyImpact or RoomMessage.EncounterClear or RoomMessage.BossMist) ReadEnemyMessage(id, kind, data);
        else if (kind == RoomMessage.Damage)
        {
            int hp = data.GetShort(), mp = data.GetShort(), style = data.GetInt();
            RoomWire.CheckEnd(data);
            DamageReceived?.Invoke(id, hp, mp, style);
        }
        else
        {
            var step = MagicEvent.Read(data);
            RoomWire.CheckEnd(data);
            MagicReceived?.Invoke(id, step);
        }
    }

    // To everyone: a client sends it to the host, which passes it on.
    private void Share(RoomMessage kind, Action<NetDataWriter> body)
    {
        if (disposed || Room == null || !Room.Started || End != RoomEnd.None || (host == null && server == null)) return;
        writer.Reset();
        MatchHeader(writer, kind);
        writer.Put((ushort)Room.LocalPlayer.Id);
        body(writer);
        if (host != null) foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        else server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Tells everyone about a number that popped up on the local player.</summary>
    internal void SendDamage(int hp, int mp, int style) => Share(RoomMessage.Damage, w =>
    {
        w.Put((short)Math.Max(-9999, Math.Min(9999, hp)));
        w.Put((short)Math.Max(-9999, Math.Min(9999, mp)));
        w.Put(style);
    });

    internal void SendMagic(MagicEvent step) => Share(RoomMessage.Magic, step.Write);

    // Host only: the target gets the hit to apply.
    private void DeliverHit(int from, int target, HitInfo hit)
    {
        if (target == from) return;
        if (target == Room.LocalPlayer.Id) HitReceived?.Invoke(from, hit);
        else
        {
            var victim = members.FirstOrDefault(pair => pair.Value.Id == target).Key;
            if (victim == null) return;
            writer.Reset();
            MatchHeader(writer, RoomMessage.Hit);
            writer.Put((ushort)from);
            hit.Write(writer);
            victim.Send(writer, DeliveryMethod.ReliableOrdered);
        }
    }

    /// <summary>The local world is ready: the battle map is loaded and the player stands at the spawn.</summary>
    internal void MarkLoaded()
    {
        if (host != null) { loaded.Add(Room.LocalPlayer.Id); return; }
        writer.Reset();
        MatchHeader(writer, RoomMessage.Loaded);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host only: whether every player in the room has reported being loaded.</summary>
    internal bool AllLoaded => host != null && Room.Players.All(p => loaded.Contains(p.Id));

    /// <summary>Host only: removes every guest that has not reported being loaded, so the match can go on without them.</summary>
    internal void DropUnloaded()
    {
        if (host == null) return;
        foreach (var peer in members.Keys.ToArray())
        {
            if (!members.TryGetValue(peer, out var player) || loaded.Contains(player.Id)) continue;
            LogRoom($"Dropped player {player.Id}: not loaded in time.");
            Remove(peer, RoomEnd.Timeout);
        }
    }

    /// <summary>Host only: tells every client to start the countdown. The host starts its own at the same moment.</summary>
    internal void SendBegin(int countdownSeconds, int roundSeconds)
    {
        if (host == null) return;
        writer.Reset();
        MatchHeader(writer, RoomMessage.Begin);
        writer.Put((byte)countdownSeconds);
        writer.Put((ushort)roundSeconds);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    internal void PublishClock(int tick)
    {
        if (host == null) return;
        writer.Reset(); MatchHeader(writer, RoomMessage.Clock); writer.Put(tick);
        // Boss playback and contacts for this frame must arrive before the client is allowed to step it.
        var delivery = EnemySync.BossRound ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable;
        foreach (var peer in members.Keys) peer.Send(writer, delivery);
    }

    internal void ReportKnockout()
    {
        if (host != null) { KnockoutReceived?.Invoke(Room.LocalPlayer.Id); return; }
        writer.Reset(); MatchHeader(writer, RoomMessage.Knockout);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    internal void FinishRescue(int casualty, int ticket)
    {
        if (host != null) { RescueCompleted?.Invoke(Room.LocalPlayer.Id, casualty, ticket); return; }
        writer.Reset(); MatchHeader(writer, RoomMessage.RescueDone); writer.Put((ushort)casualty); writer.Put(ticket);
        server.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    internal void PublishLife(int id, LifeState state, int helper, int deadline, int ticket)
    {
        if (host == null) return;
        writer.Reset(); MatchHeader(writer, RoomMessage.Life); writer.Put((ushort)id); writer.Put((byte)state);
        writer.Put(helper); writer.Put(deadline); writer.Put(ticket);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        LifeReceived?.Invoke(id, state, helper, deadline, ticket);
    }

    internal void PublishResult(int faction)
    {
        if (host == null || Sealed) return;
        Sealed = true;
        CurrentScore.Winner = faction;
        pendingResult.UnionWith(members.Keys);
        ResultFrame = MatchClock.Frame;
        writer.Reset(); MatchHeader(writer, RoomMessage.Result); writer.Put(faction); writer.Put(ResultFrame);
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
        arriving.Remove(peer);
        if (members.Count == 0 && !Room.Settings.IsSimulation && Room.Started) End = RoomEnd.Closed;
        pendingResult.Remove(peer);
        introduced.Remove(player.Id);
        PublishChat(ChatKind.Left, player);
        loaded.Remove(player.Id);
        decoders.Remove(player.Id);
        Room.Players.Remove(player);
        ForgetSim(player.Id);
        RefreshFactions();
        rosterDirty = true;
    }

    private void RequestReady(bool value)
    {
        if (host != null || !InRoom || Room.Started) return;
        LogRoom(value ? "Local player marked ready." : "Local player cleared ready status.");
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

    // Takes everyone to the simulation lobby. Guests need not be ready: they get ready there, per map.
    private void StartSimulation()
    {
        if (host == null || Room.Started || !Room.CanStartSimulation) return;
        var route = Room.Settings.Mode;
        Room.Settings.Mode = RotationMode.Simulation;
        StartMatch();
        if (!Room.Started) Room.Settings.Mode = route;
    }

    private void StartMatch()
    {
        if (host == null || Room.Started || !(Room.Settings.IsSimulation ? Room.CanStartSimulation : Room.AllReady)) return;
        byte[] bytes = MatchConfiguration.Encode(Room.Settings);
        try { MatchConfiguration.Save(presetPath, MatchConfiguration.Encode(Room.Settings, preset: true)); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Plugin.Logger?.LogWarning("Saving room configuration: " + ex.Message);
            Room.ConfigStatus = Localization.CradleNoelsText.cradlenoels_config_save_failed;
            return;
        }

        if (!Room.Settings.IsSimulation) PublishChat(ChatKind.Started);
        // Deliver the final roster first. Only the JSON packet commits the start on clients.
        RoomWire.WriteRoster(writer, Room);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        writer.Reset();
        writer.Put((byte)RoomMessage.Start); writer.Put(epoch);
        writer.Put(bytes);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        rosterDirty = false;
        Room.ConfigStatus = "";
        StartSeries();
    }

    // Returns true when the rules changed and were sent.
    private bool BroadcastRules()
    {
        RoomWire.WriteSettings(writer, Room.Settings);
        if (lastSettings != null && writer.AsReadOnlySpan().SequenceEqual(lastSettings)) return false;
        lastSettings = writer.CopyData();
        // LiteNetLib may already know a peer whose connected callback has not been polled.
        // Only initialized members can receive snapshots after their ordered Welcome packet.
        foreach (var peer in members.Keys) peer.Send(lastSettings, DeliveryMethod.ReliableOrdered);
        return true;
    }

    internal void Poll()
    {
        if (disposed) return;
        net.PollEvents();
        if (HostLeftAlone) { Dispose(); return; }
        if (End != RoomEnd.None) return;
        if (host == null && !InRoom && clock.ElapsedMilliseconds >= JoinTimeoutMs) { End = RoomEnd.Timeout; return; }
        if (Room?.Started == true) PollRound();
        if (host == null)
        {
            if (InRoom && End == RoomEnd.None && !Room.Started) SendProfile();
            return;
        }
        if (members.Count == 0) return;
        // Reuse a buffer and compare at 5 Hz so all nested list edits coalesce into one reliable update.
        if ((!Room.Started || SimLobby) && clock.ElapsedMilliseconds >= nextSettingsCheck)
        {
            nextSettingsCheck = clock.ElapsedMilliseconds + 200;
            if (BroadcastRules()) RulesChangedInSimLobby();
        }
        if (rosterDirty)
        {
            RoomWire.WriteRoster(writer, Room);
            foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
            SimChanged?.Invoke();
            rosterDirty = false;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        LogRoom(End == RoomEnd.None ? "Closing room connection locally." : $"Closing room connection: {End}.");
        if (Room != null)
        {
            Room.LocalPlayer.PropertyChanged -= LocalProfileChanged;
            Room.KickRequested -= Kick;
            Room.Settings.PropertyChanged -= FactionRulesChanged;
            Room.NextFactionRequested -= NextLocalFaction;
            Room.ReadyRequested -= RequestReady;
            Room.SimulationRequested -= StartSimulation;
            Room.StartRequested -= StartMatch;
        }
        net.Stop();
        members.Clear();
    }
}
