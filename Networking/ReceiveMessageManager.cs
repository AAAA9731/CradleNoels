using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CradleNoels.DataStruct;

namespace CradleNoels.Networking
{
    public static class ReceiveMessageManager
    {
        static List<PeerReceiveMessageBase> list = [];

        static List<bool> debugEnabledList = [];

        public static void Init()
        {
            Type baseType = typeof(PeerReceiveMessageBase);
            var subTypes = Assembly.GetExecutingAssembly()
                .GetTypes()
                .Where(t => t.BaseType == baseType);
            foreach (var type in subTypes)
            {
                RegisterReceiveMessage((PeerReceiveMessageBase)Activator.CreateInstance(type));
            }
        }

        public static void RegisterReceiveMessage(PeerReceiveMessageBase receive)
        {
            list.Add(receive);
            debugEnabledList.Add(false);
        }

        public static IEnumerable<PeerReceiveMessageBase> GetAllReceives(CNPeerMessage message)
        {
            for (int i = 0; i < list.Count; i++)
            {
                PeerReceiveMessageBase receive = list[i];
                if (debugEnabledList[i])
                {
                    Plugin.Logger.LogInfo(receive.ToMessageString(message));
                }
                yield return receive;
            }
        }
    }
}
