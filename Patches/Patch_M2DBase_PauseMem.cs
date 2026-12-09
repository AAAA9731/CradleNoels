using CradleNoels.Battle;
using HarmonyLib;
using m2d;

namespace CradleNoels.Patches;

// In a match the world goes on while a menu is open: monsters and other players must not freeze in mid-air.
[HarmonyPatch(typeof(M2DBase), nameof(M2DBase.PauseMem))]
internal static class Patch_M2DBase_PauseMem
{
    [HarmonyPrefix]
    private static bool Prefix() => !MatchRules.KeepsWorldRunning;
}
