using CradleNoels.Battle;
using HarmonyLib;
using m2d;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2DBase), nameof(M2DBase.ResumeMem))]
internal static class Patch_M2DBase_ResumeMem
{
    [HarmonyPrefix]
    private static bool Prefix() => !MatchRules.KeepsWorldRunning;
}
