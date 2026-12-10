using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.isStoppingGame))]
internal static class Patch_UiGameMenu_isStoppingGame
{
    private static bool Prefix(ref bool __result)
    {
        if (!MatchClock.Running) return true;
        __result = false;
        return false;
    }
}
