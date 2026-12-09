using Newtonsoft.Json;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyNoelDamageEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyNoelDamage && message.PeerId == CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            ShadowNoelExtensions.DamageNoel(message.PeerId, message.NotifyNoelDamage);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"DamageInfo:{JsonConvert.SerializeObject(message)}";
        }
    }
}
