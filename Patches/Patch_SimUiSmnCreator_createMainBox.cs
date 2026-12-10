using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// The simulator's panel boxes are made once per creator, after the game's own boxes.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.createMainBox))]
internal static class Patch_SimUiSmnCreator_createMainBox
{
    [HarmonyPostfix]
    private static void Postfix(UiSmnCreator __instance)
    {
        if (!SimBattle.Active) return;
        SimBattlePanel.Create(__instance);
    }
}
