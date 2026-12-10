using HarmonyLib;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// A puppet's magic is made from the other player's events only, never from its own chant.
[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.reawakeMagic))]
internal static class Patch_M2PrSkill_reawakeMagic
{
    [HarmonyPrefix]
    static bool Prefix(M2PrSkill __instance, ref bool __result)
    {
        if (__instance.Pr is not ShadowNoel) return true;
        __result = true;
        return false;
    }
}
