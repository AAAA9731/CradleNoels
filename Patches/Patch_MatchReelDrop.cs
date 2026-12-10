using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// No reward boxes either, from single enemies or from clearing the battle point.
[HarmonyPatch(typeof(NelItemManager), nameof(NelItemManager.dropMBoxReel))]
internal static class Patch_MatchReelDrop
{
    private static bool Prefix(ref NelItemManager.NelItemDrop __result)
    {
        if (!MatchFlow.InMatchWorld) return true;
        __result = null;
        return false;
    }
}
