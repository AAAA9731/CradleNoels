using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifySimBattleEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifySimBattle && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.NotifySimBattle(message.PeerId, message.SimBattle);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"SimBattle:{JsonConvert.SerializeObject(message)}";
        }
    }
}
