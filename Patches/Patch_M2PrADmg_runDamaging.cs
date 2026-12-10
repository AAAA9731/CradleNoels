using HarmonyLib;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// A puppet takes its damage state and pose from the other player's snapshot. Simulating it here
// would fight that, and fails on the parts of a player the puppet does not have.
[HarmonyPatch(typeof(M2PrADmg), nameof(M2PrADmg.runDamaging))]
internal static class Patch_M2PrADmg_runDamaging
{
    [HarmonyPrefix]
    static bool Prefix(M2PrADmg __instance) => __instance.Pr is not ShadowNoel && !(MatchFlow.LocalDown && __instance.Pr == ShadowNoels.LocalPlayer);
}
