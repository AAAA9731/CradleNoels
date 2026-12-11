using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(PR), nameof(PR.runUi))]
internal static class Patch_PR_runUi
{
    private static bool Prefix(PR __instance)
    {
        bool suppress = MatchFlow.Settled ||
            ((MatchFlow.LocalDown || ChatOverlay.BlocksInput) && __instance == ShadowNoels.LocalPlayer);
        if (!suppress) return true;
        // PR.runUi also rebuilds the player mesh. Keep that visual pass for inputless players.
        __instance.Anm?.checkFrameInRunning();
        return false;
    }
}
