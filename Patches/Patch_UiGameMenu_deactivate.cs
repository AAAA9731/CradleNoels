using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

// The counterpart of Patch_UiGameMenu_activate: closing the menu must not resume a world that was never paused.
[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.deactivate), new[] { typeof(bool) })]
internal static class Patch_UiGameMenu_deactivate
{
    [HarmonyPrefix]
    private static void Prefix() => MatchRules.MenuTransition = true;

    [HarmonyFinalizer]
    private static void Finalizer() => MatchRules.MenuTransition = false;
}
