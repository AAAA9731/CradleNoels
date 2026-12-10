using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.run))]
internal static class Patch_M2LpSummon_run
{
    [HarmonyPrefix]
    private static bool Prefix(M2LpSummon __instance, float fcnt, ref bool __result)
    {
        if (MatchFlow.NoEnemies)
        {
            __result = true;
            return false;
        }
        // The proximity window opens only after the idle timer reaches zero; active points still animate their border.
        if (MatchFlow.InMatchWorld && (!__instance.Reader.isActive() || __instance.is_quest_rescue) && __instance.t_ui >= -fcnt)
            __instance.t_ui = -fcnt - 1f;
        return true;
    }
}
