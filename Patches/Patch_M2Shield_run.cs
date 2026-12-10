using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2Shield), nameof(M2Shield.run))]
internal static class Patch_M2Shield_run
{
    private static bool Prefix(M2Shield __instance) => __instance.Mv is not ShadowNoel;
}
