using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2MoverPr), nameof(M2MoverPr.isEvadeO))]
internal static class Patch_M2MoverPr_isEvadeO
{
    [HarmonyPrefix]
    static bool Prefix(object __instance, ref bool __result)
    {
        if (__instance is not ShadowNoel noel) return true;
        __result = noel.IsEvadeO;
        return false;
    }
}
