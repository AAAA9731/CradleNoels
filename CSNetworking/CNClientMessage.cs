using CradleNoels.DataStruct;
using CradleNoels.SN;

namespace CradleNoels.CSNetworking
{
    public class CNClientMessage
    {
        public string NickName;
        public NoelType NoelType;
        public ColorNoelColor NoelColor;
        public int ID;
        public string HostIP;
        public int Port;
        public PartyManager.Party Party;
    }
}
