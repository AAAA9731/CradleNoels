using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyRoomUpdateEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyRoomUpdate && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.UpdateRoomConfig(message.NotifyRoomUpdate);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"Room:{JsonConvert.SerializeObject(message)}";
        }
    }
}
