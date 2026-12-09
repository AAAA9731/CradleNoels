using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// A match is a throwaway new game: it must not push the player's real autosaves out of rotation.
[HarmonyPatch(typeof(COOK), nameof(COOK.autoSave))]
internal static class Patch_COOK_autoSave
{
    [HarmonyPrefix]
    private static bool Prefix(ref UILogRow __result)
    {
        if (!MatchFlow.InMatchWorld) return true;
        __result = null;
        return false;
    }
}
