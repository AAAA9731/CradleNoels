using CradleNoels.DataStruct;

namespace CradleNoels.Networking
{
    public abstract class PeerReceiveMessageBase
    {
        public abstract bool CheckMessage(CNPeerMessage message);

        public abstract void ReceiveMessage(CNPeerMessage message);

        public abstract string ToMessageString(CNPeerMessage message);
    }
}
