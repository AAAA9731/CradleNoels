using Newtonsoft.Json;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyNoelStartBattleEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyNoelStartBattle && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            if (message.Battle.isSim)
            {
                int x, y;
                if (message.Battle.SpawnPoints.ContainsKey(CNTools.LocalID))
                {
                    x = message.Battle.SpawnPoints[CNTools.LocalID].x;
                    y = message.Battle.SpawnPoints[CNTools.LocalID].y;
                }
                else
                {
                    x = message.Battle.SpawnPoints[-1].x;
                    y = message.Battle.SpawnPoints[-1].y;
                }
                ShadowNoelExtensions.StartSimBattle(message.PeerId, x, y);
            }
            else
            {
                ShadowNoelExtensions.StartCurMapBattle(message.Battle.key, message.PeerId);
            }
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"Notify start battle, info:{JsonConvert.SerializeObject(message)}";
        }
    }
}
