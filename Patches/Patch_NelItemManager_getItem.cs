using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NelItemManager), nameof(NelItemManager.getItem))]
internal static class Patch_NelItemManager_getItem
{
    private static bool Prefix() => !MatchFlow.Spectating;
}
