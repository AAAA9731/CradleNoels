using HarmonyLib;
using nel;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.PtcVar))]
internal static class Patch_MagicItem_PtcVar
{
    private static void Prefix(MagicItem __instance, string key, double v) => MagicWatch.Variable(__instance, key, v);
}
