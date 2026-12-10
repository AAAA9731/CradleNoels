using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CradleNoels.Battle;
using System;
using HarmonyLib;
using nel.smnp;

namespace CradleNoels.Patches;

// A battle point opened for its look only (pure PvP, or a "starter only" guest) is never run: it spawns nothing and never ends.
[HarmonyPatch]
internal static class Patch_HollowSummonerRun
{
    private static IEnumerable<MethodBase> TargetMethods() => typeof(SummonerPlayer).Assembly.GetTypes()
        .Where(t => typeof(SummonerPlayer).IsAssignableFrom(t))
        .Select(t => (MethodBase)AccessTools.DeclaredMethod(t, nameof(SummonerPlayer.run), new[] { typeof(float) }))
        .Where(m => m != null);

    private static bool Prefix(SummonerPlayer __instance, ref bool __result)
    {
        if (!EnemySync.IsHollow(__instance.Summoner)) return true;
        __result = true;
        return false;
    }
}
