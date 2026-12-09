using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

// The magic page shows what the player has; choosing a magic, a cane or a tool is refused during a match.
[HarmonyPatch(typeof(UiGMCMagic), "fnClickSelGzCmdList")]
internal static class Patch_UiGMCMagic_fnClickSelGzCmdList
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchRules.Refuses()) return true;
        __result = false;
        return false;
    }
}
