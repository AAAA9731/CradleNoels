using HarmonyLib;
using nel;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(EnemySummoner), nameof(EnemySummoner.close))]
    public class Patch_EnemySummoner_close
    {
        [HarmonyPrefix]
        static bool Prefix(EnemySummoner __instance, ref EnemySummoner __result)
        {
            if (CNTools.SyncType != EnemySyncType.StarterOnly && CNTools.HasSyncEnemy())
            {
                __result = __instance;
                return false;
            }
            return true;
        }
    }
}
