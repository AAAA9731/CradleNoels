using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(Map2d), nameof(Map2d.assignCenterPlayer))]
internal static class Patch_Map2d_assignCenterPlayer
{
    [HarmonyPrefix]
    static bool Prefix() => !ShadowNoels.Spawning;
}
