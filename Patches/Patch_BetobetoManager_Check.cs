using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// The wet/dirty overlay of "noel" is one manager shared by every Noel; only the local player may change it.
[HarmonyPatch(typeof(BetobetoManager), nameof(BetobetoManager.Check), [typeof(PR), typeof(NelAttackInfo), typeof(bool), typeof(bool)])]
internal static class Patch_BetobetoManager_Check
{
    [HarmonyPrefix]
    static bool Prefix(PR __0) => !MatchFlow.InMatchWorld && __0 is not ShadowNoel;
}
