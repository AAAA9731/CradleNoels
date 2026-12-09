using Newtonsoft.Json;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyNoelMagicEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyNoelMagic && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            ShadowNoelExtensions.SetNoelMagic(message.PeerId, message.NotifyNoelMagic);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"MagicInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
