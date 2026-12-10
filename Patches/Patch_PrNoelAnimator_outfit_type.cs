using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(PrNoelAnimator), nameof(PrNoelAnimator.outfit_type), MethodType.Getter)]
internal static class Patch_PrNoelAnimator_outfit_type
{
    private static bool Prefix(PrNoelAnimator __instance, ref PRNoel.OUTFIT __result)
    {
        if (__instance.Pr is not ShadowNoel { RemoteState: { } state }) return true;
        __result = (PRNoel.OUTFIT)state.Outfit;
        return false;
    }
}
