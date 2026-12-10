using HarmonyLib;
using m2d;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NAI), nameof(NAI.getSeachPrPow))]
internal static class Patch_NAI_getSeachPrPow
{
    private static bool Prefix(M2Attackable _Pr, ref float __result)
    {
        if (_Pr is not PR pr || !MatchFlow.IsSpectator(pr)) return true;
        __result = 1000f;
        return false;
    }
}
