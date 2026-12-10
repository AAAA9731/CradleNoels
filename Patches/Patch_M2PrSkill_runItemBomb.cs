using HarmonyLib;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// Holding and throwing a bomb is read off the keyboard, which is the local player's. A puppet's bomb moves by events only.
[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.runItemBomb))]
internal static class Patch_M2PrSkill_runItemBomb
{
    [HarmonyPrefix]
    static bool Prefix(M2PrSkill __instance, ref bool __result)
    {
        if (__instance.Pr is not ShadowNoel) return true;
        __result = true;
        return false;
    }
}
