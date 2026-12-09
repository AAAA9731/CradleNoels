using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2MoverPr), nameof(M2MoverPr.isAtkO))]
internal static class Patch_M2MoverPr_isAtkO
{
    [HarmonyPrefix]
    static bool Prefix(object __instance, ref bool __result)
    {
        if (__instance is not ShadowNoel noel) return true;
        __result = noel.IsAtkO;
        return false;
    }
}
