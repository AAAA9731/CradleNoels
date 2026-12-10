using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Each bool method defaults to false when a spectator cannot participate.
[HarmonyPatch]
internal static class Patch_PR_spectatorInteractions
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PR), nameof(PR.canGetMana));
        yield return AccessTools.Method(typeof(PR), nameof(PR.initAbsorb));
        yield return AccessTools.Method(typeof(PR), nameof(PR.canApplyGasDamage));
        yield return AccessTools.Method(typeof(PR), nameof(PR.canApplyMistDamage));
        yield return AccessTools.Method(typeof(PR), nameof(PR.getHitType));
    }

    private static bool Prefix(PR __instance) => !MatchFlow.IsSpectator(__instance);
}
