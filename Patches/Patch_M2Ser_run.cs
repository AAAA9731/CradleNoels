using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2Ser), nameof(M2Ser.run))]
internal static class Patch_M2Ser_run
{
    private static bool Prefix(M2Ser __instance, ref bool __result)
    {
        if (__instance.Mv is not ShadowNoel) return true;
        __result = true;
        return false;
    }
}
