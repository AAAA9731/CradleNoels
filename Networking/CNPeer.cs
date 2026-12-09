using LiteNetLib;
using LiteNetLib.Utils;
using ProtoBuf;
using System.IO;
using UnityEngine;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking
{
    public class CNPeer : MonoBehaviour
    {
        NetManager localPeer;

        private void Awake()
        {
            EventBasedNetListener listener = new();
            localPeer = new(listener);
            listener.ConnectionRequestEvent += Listener_ConnectionRequestEvent;
            listener.PeerConnectedEvent += Listener_PeerConnectedEvent;
            listener.NetworkReceiveEvent += Listener_NetworkReceiveEvent;
            listener.PeerDisconnectedEvent += Listener_PeerDisconnectedEvent;
        }

        private void Listener_PeerConnectedEvent(NetPeer peer)
        {
            Plugin.Logger.LogInfo($"peer connected: {peer.EndPoint.ToString()}");
        }

        private void Update()
        {
            if (DB.MainPR == null || DB.MainPR.Mp == null)
            {
                return;
            }
            CNTools.SendUpdateToAllPeers(CNTools.LocalID);
            if (CNTools.Type == NetWorkType.Host)
            {
                CNTools.UpdateRoomConfigToAllPeers();
            }
            localPeer?.PollEvents();
            CNTools.UpdateAllNoels();
            CNTools.SetAllNickNameBgs();
            CNTools.CheckEnemyEmptyAndEndBattle();
        }

        private void Listener_ConnectionRequestEvent(ConnectionRequest request)
        {
            Plugin.Logger.LogInfo($"peer got request: {request.RemoteEndPoint}");
            request.AcceptIfKey(DB.P2P_ACCESS_KEY);
        }

        private void Listener_NetworkReceiveEvent(NetPeer peer, NetPacketReader reader, DeliveryMethod deliveryMethod)
        {
            byte[] receivedData = new byte[reader.UserDataSize];
            reader.GetBytes(receivedData, reader.UserDataSize);
            using MemoryStream stream = new();
            stream.Write(receivedData, 0, receivedData.Length);
            stream.Seek(0, SeekOrigin.Begin);
            CNPeerMessage message = Serializer.Deserialize<CNPeerMessage>(stream);
            foreach (PeerReceiveMessageBase receive in ReceiveMessageManager.GetAllReceives(message))
            {
                if (receive.CheckMessage(message))
                {
                    receive.ReceiveMessage(message);
                }
            }
            if (!DB.peerDelays.ContainsKey(message.PeerId))
            {
                DB.peerDelays.Add(message.PeerId, 0);
            }
            DB.peerDelays[message.PeerId] = peer.Ping;
        }

        private void Listener_PeerDisconnectedEvent(NetPeer peer, DisconnectInfo disconnectInfo)
        {
            if (disconnectInfo.AdditionalData.AvailableBytes == 0)
            {
                return;
            }
            int id = disconnectInfo.AdditionalData.GetInt();
            CNTools.CleanUpClient(id);
        }

        public void SendToAll(byte[] content, DeliveryMethod delivery)
        {
            NetDataWriter writer = new();
            writer.Put(content);
            localPeer.SendToAll(writer, delivery);
        }

        public void ConnectPeer(string ip, int port)
        {
            Plugin.Logger.LogInfo($"peer connect {ip}:{port}");
            localPeer.Connect(ip, port, DB.P2P_ACCESS_KEY);
            CNTools.PeerInited = true;
        }

        public int StartPeer()
        {
            localPeer.Start();
            return GetPeerPort();
        }

        public int GetPeerPort()
        {
            return localPeer.LocalPort;
        }

        private void OnDestroy()
        {
            NetDataWriter writer = new();
            writer.Put(CNTools.LocalID);
            foreach (NetPeer peer in localPeer)
            {
                localPeer.DisconnectPeer(peer, writer);
            }
            localPeer.Stop();
            DB.InitConfig = null;
            DB.noelIns.Clear();
            DB.partyInfos.Clear();
            DB.peerInfos.Clear();
            DB.peerConfigs.Clear();
            DB.peerDelays.Clear();
            DB.CleanUp();
            CNTools.CleanUp();
        }
    }
}
