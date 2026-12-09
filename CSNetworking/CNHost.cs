using LiteNetLib;
using LiteNetLib.Utils;
using Newtonsoft.Json;
using UnityEngine;
using CradleNoels.DataStruct;
using CradleNoels.SN;
using XX;

namespace CradleNoels.CSNetworking
{
    public class CNHost : MonoBehaviour
    {
        NetManager host;

        NetManager transferHost;

        private void Awake()
        {
            EventBasedNetListener listener = new();
            host = new(listener);
            listener.ConnectionRequestEvent += Listener_ConnectionRequestEvent;
            listener.PeerConnectedEvent += Listener_PeerConnectedEvent;
            listener.NetworkReceiveEvent += Listener_NetworkReceiveEvent;
            EventBasedNetListener transferListener = new();
            transferHost = new(transferListener);
            transferListener.ConnectionRequestEvent += TransferListener_ConnectionRequestEvent;
            transferListener.PeerConnectedEvent += TransferListener_PeerConnectedEvent;
            CNTools.LocalID = 0;
            PartyManager.Party party = PartyManager.InitNewParty(0);
            DB.partyInfos.Add(0, party);
            if (DB.InitConfig.InvisibleNickname)
            {
                ShadowNoelExtensions.GenerateMainPRNickname(TX.Get("multiplayer_noel_nickname") + CNTools.LocalID.ToString());
            }
            else
            {
                ShadowNoelExtensions.GenerateMainPRNickname(DB.InitConfig.nickName == "" ? $"Nickname#{CNTools.LocalID}" : DB.InitConfig.nickName);
            }
            CNTools.SetAllNickNameBgs();
        }

        private void Update()
        {
            host?.PollEvents();
            transferHost?.PollEvents();
        }

        public int GetPort()
        {
            return host.LocalPort;
        }

        public void StartHost(int port = 47210)
        {
            if (host is null)
            {
                Plugin.Logger.LogWarning("CNHost not initialized!");
                return;
            }
            host.Start(port);
            Plugin.Logger.LogInfo($"CNHost started, port:{port}");
            transferHost.Start(port + 1);
            Plugin.Logger.LogInfo($"CN sync transfer host started, port:{port + 1}");
        }

        public void SendMute(int id)
        {
            CNHostMessage message = new()
            {
                MutePlayer = true,
                PlayerID = id
            };
            NetDataWriter writer = new();
            writer.Put(JsonConvert.SerializeObject(message));
            CNTools.PeerDic[id].Send(writer, DeliveryMethod.ReliableOrdered);
        }

        private void TransferListener_ConnectionRequestEvent(ConnectionRequest request)
        {
            Plugin.Logger.LogInfo($"Transfer host got request: {request.RemoteEndPoint}");
            if (host.ConnectedPeersCount < DB.MaxPlayerCount - 1 /* max connections */)
                request.AcceptIfKey(DB.TRANSFER_ACCESS_KEY);
            else
                request.Reject();
        }

        private void Listener_ConnectionRequestEvent(ConnectionRequest request)
        {
            Plugin.Logger.LogInfo($"Host got request: {request.RemoteEndPoint}");
            if (host.ConnectedPeersCount < DB.MaxPlayerCount - 1 /* max connections */)
                request.AcceptIfKey(DB.CONNECTION_ACCESS_KEY);
            else
                request.Reject();
        }

        private void TransferListener_PeerConnectedEvent(NetPeer peer)
        {
            Plugin.Logger.LogInfo($"CNTransfer host got connection: {peer.EndPoint}");
            NetDataWriter writer = new();
            writer.Put(DB.SyncSaveContentBuffer);
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
            Plugin.Logger.LogInfo("CNTransfer host transfered map data");
        }

        private void Listener_PeerConnectedEvent(NetPeer peer)
        {
            Plugin.Logger.LogInfo($"CNMain host got connection: {peer.EndPoint}");
            NetDataWriter writer = new();
            int id = CNTools.Unique_ID;
            CNHostMessage message = new()
            {
                ClientIP = peer.EndPoint.Address.ToString(),
                HostPort = CNTools.peer.GetPeerPort(),
                InitID = id,
                PeerInfos = [.. DB.peerInfos],
                PeerConfigs = [.. DB.peerConfigs],
                PeerParties = [.. DB.partyInfos],
                SyncHost = CNTools.SimBattleSyncHost,
                SyncConnectedList = CNTools.SimBattleSyncList
            };
            writer.Put(JsonConvert.SerializeObject(message));
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
            CNTools.PeerDic.Add(id, peer);
        }

        private void Listener_NetworkReceiveEvent(NetPeer peer, NetPacketReader reader, DeliveryMethod deliveryMethod)
        {
            Plugin.Logger.LogInfo("host got message");
            string json = reader.GetString();
            CNClientMessage message = JsonConvert.DeserializeObject<CNClientMessage>(json);
            CNTools.LocalIP = message.HostIP;
            if (!DB.peerInfos.ContainsKey(0))
            {
                DB.peerInfos.Add(0, new()
                {
                    IP = CNTools.LocalIP,
                    Port = CNTools.peer.GetPeerPort()
                });
            }
            ConnectPeerInfo info = new()
            {
                IP = peer.EndPoint.Address.ToString(),
                Port = message.Port
            };
            DB.peerInfos.Add(message.ID, info);
            ClientConfig config = new()
            {
                Nickname = message.NickName,
                NoelType = message.NoelType,
                NoelColor = message.NoelColor
            };
            DB.peerConfigs.Add(message.ID, config);
        }

        private void OnDestroy()
        {
            host.DisconnectAll();
            host.Stop();
            DB.InitConfig = null;
        }
    }
}
