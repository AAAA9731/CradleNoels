using System;
using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.activateMap), new Type[0])]
internal static class Patch_UiGameMenu_activateMap
{
    [HarmonyPrefix]
    private static bool Prefix(UiGameMenu __instance, ref nel.UiBoxDesignerFamily __result)
    {
        if (!MatchFlow.InMatchWorld) return true;
        __result = __instance;
        return false;
    }
}
