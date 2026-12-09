using Newtonsoft.Json;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifyGetCoinEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifyGetCoin && message.PeerId != CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            NotifyCoinChanged coin = message.NotifyCoinChanged;
            CNTools.GetCoin(coin.PartyID, coin.coinType, coin.count);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"Item:{JsonConvert.SerializeObject(message)}";
        }
    }
}
