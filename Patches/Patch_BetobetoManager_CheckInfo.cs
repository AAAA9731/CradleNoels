using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// The same, for the overload the ground and puddle checks use.
[HarmonyPatch(typeof(BetobetoManager), nameof(BetobetoManager.Check), [typeof(PR), typeof(BetoInfo), typeof(bool), typeof(bool)])]
internal static class Patch_BetobetoManager_CheckInfo
{
    [HarmonyPrefix]
    static bool Prefix(PR __0) => !MatchFlow.InMatchWorld && __0 is not ShadowNoel;
}
