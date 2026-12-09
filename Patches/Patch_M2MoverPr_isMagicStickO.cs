using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2MoverPr), nameof(M2MoverPr.isMagicStickO))]
internal static class Patch_M2MoverPr_isMagicStickO
{
    [HarmonyPrefix]
    static bool Prefix(object __instance, ref bool __result)
    {
        if (__instance is not ShadowNoel noel) return true;
        __result = noel.ChantMagic;
        return false;
    }
}
