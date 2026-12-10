using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// The host's saved simulator files are put into the file list when the list is empty.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.prepareWholeFiles))]
internal static class Patch_SimUiSmnCreator_prepareWholeFiles
{
    [HarmonyPostfix]
    private static void Postfix(UiSmnCreator __instance)
    {
        if (!SimBattle.Active) return;
        SimBattle.PrepareFiles(__instance);
    }
}
