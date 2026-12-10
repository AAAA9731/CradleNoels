using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// Spawns of a simulation match are placed from its lobby, so the editor's start point row is hidden.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.initSED))]
internal static class Patch_SimUiSmnCreator_initSED
{
    [HarmonyPostfix]
    private static void Postfix(SmncStageEditor __result)
    {
        if (SimBattle.Active) SimBattlePanel.HideStartRow(__result);
    }
}
