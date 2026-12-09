using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Pure PvP has no battle points: the summoner point never shows its prompt or opens a fight.
[HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.run))]
internal static class Patch_M2LpSummon_run
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchFlow.NoEnemies) return true;
        __result = true;
        return false;
    }
}
