using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// A puppet losing its magic must not scatter mana that the local player could pick up.
[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.killHoldMagic), [typeof(MANA_HIT), typeof(bool), typeof(bool)])]
internal static class Patch_M2PrSkill_killHoldMagic
{
    [HarmonyPrefix]
    static void Prefix(M2PrSkill __instance, ref MANA_HIT split_mana)
    {
        if (__instance.Pr is ShadowNoel) split_mana = MANA_HIT.NOUSE;
    }
}
