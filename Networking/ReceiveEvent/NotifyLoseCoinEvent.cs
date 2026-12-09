using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyLoseCoinEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyLoseCoin && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            NotifyCoinChanged coin = message.NotifyCoinChanged;
            CNTools.LoseCoin(coin.PartyID, coin.coinType, coin.count);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"Item:{JsonConvert.SerializeObject(message)}";
        }
    }
}
