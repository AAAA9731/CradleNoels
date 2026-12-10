using System;
using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

// Marks the call in which the game menu pauses the world, so that the pause can be skipped during a match.
[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.activate), new Type[0])]
internal static class Patch_UiGameMenu_activate
{
    [HarmonyPrefix]
    private static bool Prefix()
    {
        if (MatchFlow.Settled || MatchFlow.LocalDown || ChatOverlay.BlocksInput) return false;
        MatchRules.MenuTransition = true;
        return true;
    }

    [HarmonyFinalizer]
    private static void Finalizer() => MatchRules.MenuTransition = false;
}
