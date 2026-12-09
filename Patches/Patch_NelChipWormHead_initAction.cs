using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// In a match the worm wall is taken apart right after the game sets it up, and left as a contact hazard.
[HarmonyPatch(typeof(NelChipWormHead), nameof(NelChipWormHead.initAction))]
internal static class Patch_NelChipWormHead_initAction
{
    [HarmonyPostfix]
    private static void Postfix(NelChipWormHead __instance) => WormWalls.Replace(__instance);
}
