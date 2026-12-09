using Newtonsoft.Json;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class InitNoelEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.InitNoel && message.PeerId != CNTools.LocalID && !DB.noelIns.ContainsKey(message.PeerId);
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            IniConfig config = message.InitNoelConfig;
            DB.partyInfos.Add(message.PeerId, config.PartyConfig);
            ShadowNoelExtensions.GenerateShadowNoel(config.ClientConfig, config.Id);
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"InitNoel:{JsonConvert.SerializeObject(message)}";
        }
    }
}
