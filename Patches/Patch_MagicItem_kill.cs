using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.kill))]
internal static class Patch_MagicItem_kill
{
    private static void Prefix(MagicItem __instance, out bool __state)
    {
        __state = !__instance.killed && MagicWatch.Owned(__instance);
        if (__state) MagicWatch.Observe(__instance, true);
    }

    private static void Postfix(MagicItem __instance, bool __state)
    {
        if (__state) MagicWatch.End(__instance);
    }
}
