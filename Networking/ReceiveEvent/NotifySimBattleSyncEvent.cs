using nel.mgm.smncr;
using Newtonsoft.Json;
using PixelLiner.PixelLinerLib;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking.ReceiveEvent
{
    public class NotifySimBattleSyncEvent : PeerReceiveMessageBase
    {
        public override bool CheckMessage(CNPeerMessage message)
        {
            return message.Type == CNPeerMessageType.NotifySimBattleSync && message.PeerId == CNTools.LocalID;
        }

        public override void ReceiveMessage(CNPeerMessage message)
        {
            if (message.SyncSimBattle.SyncID == -1)
            {
                ByteArray array = new(message.SyncSimBattle.SyncSimBattleData);
                SmncFile.readFromFile(array, CNTools.USC.M2D, (file, _) =>
                {
                    CNTools.CurSimFile = file;
                    CNTools.USC.AFiles.Add(file);
                    CNTools.USC.initFileSelection(file, true);
                    CNTools.SimBattleSynced = true;
                    CNTools.UpdateSimUI?.Invoke();
                });
            }
            else
            {
                CNTools.SendBackSimBattleSyncData(message.SyncSimBattle.SyncID);
            }
        }

        public override string ToMessageString(CNPeerMessage message)
        {
            return $"SimBattleSync:{JsonConvert.SerializeObject(message)}";
        }
    }
}
