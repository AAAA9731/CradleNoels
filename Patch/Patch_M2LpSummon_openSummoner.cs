using HarmonyLib;
using nel;
using UnityEngine;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.openSummoner))]
    public class Patch_M2LpSummon_openSummoner
    {
        [HarmonyPrefix]
        static bool Prefix(M2LpSummon __instance)
        {
            CNTools.TotalBattleNoelCount = CNTools.GetBattleNoelCounts(__instance);
            if (DB.StartedBattleSummonerKeys.Contains(__instance.key))
            {
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        static void Postfix(M2LpSummon __instance)
        {
            if (CNTools.BattleStarterID == -1)
            {
                CNTools.BattleStarterID = CNTools.LocalID;
                if (CNTools.SimBattleReady)
                {
                    CNTools.SendSimBattleStartToAllPeers(CNTools.LocalID);
                }
                else
                {
                    CNTools.SendBattleStartToAllPeers(__instance.key, CNTools.LocalID);
                }
            }
            CNTools.BattleStartT = Time.time;
            DB.IsInBattle = true;
            DB.CurEnemies.Clear();
            DB.StartedBattleSummonerKeys.Add(__instance.key);
        }
    }
}
