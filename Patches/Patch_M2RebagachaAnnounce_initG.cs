using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2RebagachaAnnounce), nameof(M2RebagachaAnnounce.initG))]
internal static class Patch_M2RebagachaAnnounce_initG
{
    [HarmonyPrefix]
    static bool Prefix() => !ShadowNoels.Spawning;
}
