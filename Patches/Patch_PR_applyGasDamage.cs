using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// Gas and mist damage is decided on each player's own machine.
[HarmonyPatch(typeof(PR), nameof(PR.applyGasDamage), [typeof(MistManager.MistKind), typeof(float)])]
internal static class Patch_PR_applyGasDamage
{
    [HarmonyPrefix]
    static bool Prefix(PR __instance, ref int __result)
    {
        if (__instance is not ShadowNoel) return true;
        __result = 0;
        return false;
    }
}
