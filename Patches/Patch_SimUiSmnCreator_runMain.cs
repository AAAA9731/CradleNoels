using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// Runs the panel's frame work (queued start, return to the panel, its keys) before the game's own state.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.runMain))]
internal static class Patch_SimUiSmnCreator_runMain
{
    [HarmonyPrefix]
    private static void Prefix(UiSmnCreator __instance)
    {
        if (!SimBattle.Active) return;
        SimBattlePanel.Run(__instance);
    }
}
