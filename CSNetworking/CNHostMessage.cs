using System.Collections.Generic;
using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.CSNetworking
{
    public class CNHostMessage
    {
        public string ClientIP;

        public int HostPort;

        public bool InitOther;

        public int ExcludeID;

        public int InitID;

        public bool MutePlayer;

        public int PlayerID;

        public int SyncHost;

        public List<int> SyncConnectedList;

        public List<KeyValuePair<int, ConnectPeerInfo>> PeerInfos;

        public List<KeyValuePair<int, ClientConfig>> PeerConfigs;

        public List<KeyValuePair<int, PartyManager.Party>> PeerParties;
    }

    public class ConnectPeerInfo
    {
        public string IP;
        public int Port;
    }
}
