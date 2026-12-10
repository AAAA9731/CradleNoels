using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// While a spawn is being placed, the move reports its point and the file is left as it is.
[HarmonyPatch(typeof(SmncStageEditor), nameof(SmncStageEditor.decideMakingStgo))]
internal static class Patch_SimSmncStageEditor_decideMakingStgo
{
    [HarmonyPrefix]
    private static bool Prefix(SmncStageEditor __instance, bool cancel_overwrite, ref bool __result)
    {
        if (!SimBattle.Active || !SimBattlePanel.Placing || __instance.state != SmncStageEditor.STATE.MOVE || !__instance.StgoMaking.valid) return true;
        __result = true;
        // A cancelled move keeps the previous point.
        if (!cancel_overwrite) SimBattlePanel.Captured(__instance.StgoMaking.x, __instance.StgoMaking.y);
        return false;
    }
}
