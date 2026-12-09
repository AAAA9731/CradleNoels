using LiteNetLib;
using LiteNetLib.Utils;
using nel;
using Newtonsoft.Json;
using System.Linq;
using UnityEngine;
using CradleNoels.SN;
using XX;

namespace CradleNoels.CSNetworking
{
    public class CNClient : MonoBehaviour
    {
        NetManager client;

        NetPeer hostPeer;

        public int peerID;

        private void Awake()
        {
            EventBasedNetListener listener = new();
            client = new(listener);
            listener.PeerConnectedEvent += Listener_PeerConnectedEvent;
            listener.NetworkReceiveEvent += Listener_NetworkReceiveEvent;
            listener.PeerDisconnectedEvent += Listener_PeerDisconnectedEvent;
        }

        private void Update()
        {
            client?.PollEvents();
            CNTools.SendInitToAllPeers(CNTools.LocalID);
        }

        private void Listener_PeerConnectedEvent(NetPeer peer)
        {
            hostPeer = peer;
        }

        public void ConnectHost(string ip = "localhost", int port = 4721)
        {
            client.Start();
            client.Connect(ip, port, DB.CONNECTION_ACCESS_KEY);
        }

        private void Listener_NetworkReceiveEvent(NetPeer peer, NetPacketReader reader, DeliveryMethod deliveryMethod)
        {
            Plugin.Logger.LogInfo(peer.EndPoint.Address.ToString());
            string json = reader.GetString();
            CNHostMessage message = JsonConvert.DeserializeObject<CNHostMessage>(json);
            reader.Recycle();
            if (message.MutePlayer)
            {
                CNTools.ToggleMute();
                return;
            }
            peerID = message.InitID;
            CNTools.LocalID = message.InitID;
            CNTools.SimBattleSyncHost = message.SyncHost;
            CNTools.SimBattleSyncList.AddRange(message.SyncConnectedList);
            DB.LocalNoelParty = message.InitID;
            DB.partyInfos = message.PeerParties.Select(x => x.Value).ToDictionary(x => x.ID);
            PartyManager.Party party = PartyManager.InitNewParty(message.InitID);
            DB.partyInfos.Add(message.InitID, party);
            CNTools.LocalIP = message.ClientIP;
            CNTools.ConnectOtherPeer(message.PeerInfos, peer, message.HostPort);
            CNTools.GenerateAllNoels(message.PeerConfigs);
            NetDataWriter writer = new();
            CNClientMessage message1 = new()
            {
                ID = peerID,
                HostIP = peer.EndPoint.Address.ToString(),
                Port = CNTools.peer.GetPeerPort(),
                NickName = DB.InitConfig.nickName,
                NoelType = DB.InitConfig.NoelType,
                Party = party
            };
            writer.Put(JsonConvert.SerializeObject(message1));
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
            Plugin.Logger.LogInfo("client sent message");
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

        private void Listener_PeerDisconnectedEvent(NetPeer peer, DisconnectInfo disconnectInfo)
        {
            if (disconnectInfo.AdditionalData.AvailableBytes != 0 && disconnectInfo.AdditionalData.GetBool())
            {
                DB.CNHostKicked = true;
            }
            DB.CNHostClosed = true;
            ((NelM2DBase)DB.MainPR.M2D).quitGame("SceneTitle");
        }

        private void OnDestroy()
        {
            NetDataWriter writer = new();
            writer.Put(peerID);
            client.DisconnectPeer(hostPeer, writer);
            client.Stop();
        }
    }
}
