using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NelChipWormHead), nameof(NelChipWormHead.closeAction))]
internal static class Patch_NelChipWormHead_closeAction
{
    [HarmonyPostfix]
    private static void Postfix(NelChipWormHead __instance) => WormWalls.Forget(__instance);
}
