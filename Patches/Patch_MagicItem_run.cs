using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.run))]
internal static class Patch_MagicItem_run
{
    // Guard native skill paths that try to spawn a second gameplay object from the puppet's pose.
    private static bool Prefix(MagicItem __instance, ref bool __result, out int? __state)
    {
        __state = null;
        var owner = __instance.Caster is M2ShieldHitable shield ? shield.Sld.Mv : __instance.Caster as m2d.M2Mover;
        if (owner is not ShadowNoel && !(owner is PR pr && MatchFlow.IsSpectator(pr)))
        {
            if (!__instance.killed && MagicWatch.Owned(__instance))
            {
                __state = __instance.phase;
                MagicWatch.Observe(__instance, false);
            }
            return true;
        }
        if (!MagicEvent.Supported(__instance.kind)) return true;
        if (!__instance.killed)
        {
            __instance.exploded = true;
            __instance.kill(-1f);
        }
        __result = false;
        return false;
    }

    private static void Postfix(MagicItem __instance, int? __state)
    {
        if (__state.HasValue && !__instance.killed && __state.Value != __instance.phase) MagicWatch.Observe(__instance, true);
    }
}
