using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Plugins can be looked at but not put on or taken off during a match.
[HarmonyPatch(typeof(ENHA), nameof(ENHA.attachEnhancer))]
internal static class Patch_ENHA_attachEnhancer
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchRules.Refuses()) return true;
        __result = false;
        return false;
    }
}
