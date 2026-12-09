using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyShortMsg : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyShortMsg && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.SendMsg(message.NotifyShortMsg.ID, message.NotifyShortMsg.key);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"ShortMsg:{JsonConvert.SerializeObject(message)}";
        }
    }
}
