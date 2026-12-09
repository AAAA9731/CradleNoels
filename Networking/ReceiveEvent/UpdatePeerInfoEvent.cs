using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class UpdatePeerInfoEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.UpdatePeerInfo && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.UpdatePeer(message.PeerId, message.UpdatePeerInfo);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"UpdatePeerInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
