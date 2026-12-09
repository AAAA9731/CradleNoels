using HarmonyLib;
using nel;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.closeSummoner))]
    public class Patch_M2LpSummon_closeSummoner
    {
        [HarmonyPostfix]
        static void Postfix(M2LpSummon __instance, bool defeated)
        {
            if (defeated)
            {
                CNTools.SendBattleEndToAllPeers(__instance.key, CNTools.LocalID);
                DB.IsInBattle = false;
            }
            DB.SyncHosts.Clear();
            DB.SyncClients.Clear();
            DB.peerClients.Clear();
            DB.StartedBattleSummonerKeys.Remove(__instance.key);
            CNTools.BattleStarterID = -1;
            CNTools.SimBattleSyncList.Clear();
            CNTools.SimBattleReadyList.Clear();
            CNTools.SimBattleSyncHost = -1;
            CNTools.SimBattleReady = false;
        }
    }
}
