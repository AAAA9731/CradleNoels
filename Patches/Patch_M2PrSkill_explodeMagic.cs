using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.explodeMagic))]
internal static class Patch_M2PrSkill_explodeMagic
{
    private static bool Prefix(M2PrSkill __instance, ref MagicItem _Expl, ref bool __result)
    {
        if (__instance.Pr is not ShadowNoel) return true;
        _Expl = null; __result = false;
        return false;
    }
}
