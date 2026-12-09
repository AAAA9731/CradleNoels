using Newtonsoft.Json;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyNoelEndBattleEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyNoelEndBattle && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            ShadowNoelExtensions.EndCurMapBattle();
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"Notify end battle, info:{JsonConvert.SerializeObject(message)}";
        }
    }
}
