using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyEnemyUpdateEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyEnemyUpdate && message.PeerId != CNTools.LocalID && DB.IsInBattle;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.NotifyEnemyUpdate(message.NotifyEnemyUpdate, message.PeerId);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"EnemyUpdateInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
