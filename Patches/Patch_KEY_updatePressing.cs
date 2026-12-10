using HarmonyLib;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(KEY), nameof(KEY.updatePressing))]
internal static class Patch_KEY_updatePressing
{
    private static void Postfix()
    {
        ChatOverlay.ReadKeys();
        if (ChatOverlay.BlocksInput || MatchFlow.Settled) IN.clear();
    }
}
