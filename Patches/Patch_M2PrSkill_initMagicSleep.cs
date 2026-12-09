using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.initMagicSleep))]
internal static class Patch_M2PrSkill_initMagicSleep
{
    [HarmonyPrefix]
    static bool Prefix(M2PrSkill __instance) => __instance.Pr is not ShadowNoel;
}
