using HarmonyLib;
using m2d;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(Map2d), nameof(Map2d.setTimeScale))]
internal static class Patch_Map2d_setTimeScale
{
    private static void Prefix(ref float v)
    {
        if (MatchClock.Running) v = 1f;
    }
}
