using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyNoelTransferEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyNoelTransfer && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            CNTools.TransferMainNoel(message.NotifyNoelTransfer);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"NotifyTransferInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
