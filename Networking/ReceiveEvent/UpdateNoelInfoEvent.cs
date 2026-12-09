using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class UpdateNoelInfoEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.UpdateNoelInfo && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.UpdateNoel(message.PeerId, message.UpdateNoelInfo);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"UpdateInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
