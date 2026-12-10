using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using m2d;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch]
internal static class Patch_M2Attackable_spectatorDamage
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(M2Attackable), nameof(M2Attackable.applyHpDamage));
        yield return AccessTools.Method(typeof(M2Attackable), nameof(M2Attackable.applyMpDamage));
    }

    private static bool Prefix(M2Attackable __instance) => __instance is not PR pr || !MatchFlow.IsSpectator(pr);
}
