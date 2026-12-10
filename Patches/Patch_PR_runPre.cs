using HarmonyLib;
using m2d;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(PR), nameof(PR.runPre))]
internal static class Patch_PR_runPre
{
    private static bool Prefix(PR __instance, out bool __state)
    {
        __state = Map2d.can_handle;
        if (MatchFlow.IsSpectator(__instance)) return false;
        if ((MatchFlow.LocalDown || ChatOverlay.BlocksInput) && __instance == ShadowNoels.LocalPlayer) Map2d.can_handle = false;
        return true;
    }

    private static void Finalizer(bool __state) => Map2d.can_handle = __state;
}
