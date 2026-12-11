using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.initMagicSleep))]
internal static class Patch_M2PrSkill_initMagicSleep
{
    [HarmonyPrefix]
    static bool Prefix(M2PrSkill __instance) => __instance.Pr is not ShadowNoel;
}
