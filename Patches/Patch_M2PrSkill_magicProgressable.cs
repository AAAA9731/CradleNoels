using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.magicProgressable))]
internal static class Patch_M2PrSkill_magicProgressable
{
    [HarmonyPrefix]
    static bool Prefix(M2PrSkill __instance, ref bool __result)
    {
        if (__instance.Pr is not ShadowNoel) return true;
        __result = true;
        return false;
    }
}
