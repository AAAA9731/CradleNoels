using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using m2d;
using nel;
using nel.smnp;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NDAT), nameof(NDAT.createByKey))]
internal static class Patch_EnemyCreated
{
    private static void Postfix(NelEnemy __result, string key) => EnemySync.Register(__result, key);
}

[HarmonyPatch(typeof(SummonerPlayer), nameof(SummonerPlayer.prepareEnemyConentFromScript))]
internal static class Patch_EnemyCounts
{
    private static void Postfix(SummonerPlayer __instance, List<SmnEnemyKind> AKindL) => EnemySync.Configure(__instance, AKindL);
}

[HarmonyPatch(typeof(EnemySummoner), nameof(EnemySummoner.close))]
internal static class Patch_EncounterClosed
{
    private static void Postfix(EnemySummoner __instance, bool defeated) => EnemySync.Cleared(__instance, defeated);
}

[HarmonyPatch(typeof(NAI), nameof(NAI.consider))]
internal static class Patch_EnemyTarget
{
    private static bool Prefix(NAI __instance)
    {
        if (!EnemySync.IsOwner(__instance.En)) return true;
        __instance.AimPr = EnemySync.Nearest(__instance.En);
        return __instance.AimPr != null;
    }
}

[HarmonyPatch]
internal static class Patch_ReplicaEnemyAttack
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.initPublishAtk));
    private static bool Prefix(NelEnemy __instance) => !EnemySync.IsReplica(__instance);
}

[HarmonyPatch(typeof(NAI), nameof(NAI.AimPr), MethodType.Setter)]
internal static class Patch_EnemyRetarget
{
    private static void Prefix(NAI __instance, ref M2Attackable __0)
    {
        if (__0 != null && EnemySync.IsOwner(__instance.En)) __0 = EnemySync.Nearest(__instance.En);
    }
}

[HarmonyPatch(typeof(NAI), nameof(NAI.SearchPlayerDefaultS))]
internal static class Patch_EnemySearch
{
    private static bool Prefix(NelEnemy En, ref M2Attackable __result)
    {
        if (!EnemySync.IsOwner(En)) return true;
        __result = EnemySync.Nearest(En);
        return false;
    }
}

internal static class EnemyMethods
{
    internal static IEnumerable<MethodBase> Overrides(params string[] methods) =>
        typeof(NelEnemy).Assembly.GetTypes().Where(t => typeof(NelEnemy).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(m => !m.IsAbstract && methods.Contains(m.Name));
}

[HarmonyPatch]
internal static class Patch_ReplicaSimulation
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.runPre), nameof(NelEnemy.runPhysics), nameof(NelEnemy.runPost));
    private static bool Prefix(NelEnemy __instance, MethodBase __originalMethod)
    {
        if (!EnemySync.IsReplica(__instance)) return true;
        if (__originalMethod.Name == nameof(NelEnemy.runPre)) __instance.Anm?.runPre(0f);
        if (__originalMethod.Name == nameof(NelEnemy.runPost)) __instance.Anm?.runPost(0f);
        return false;
    }
}

[HarmonyPatch]
internal static class Patch_LocalEncounterHit
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.getHitType));
    private static bool Prefix(NelEnemy __instance, ref HITTYPE __result)
    {
        if (!EnemySync.Isolated || !EnemySync.IsReplica(__instance)) return true;
        __result = HITTYPE.NONE;
        return false;
    }
}

[HarmonyPatch]
internal static class Patch_EnemyGrab
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.initAbsorb));
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(AbsorbManagerContainer), nameof(AbsorbManagerContainer.GetOrPop))]
internal static class Patch_EnemyAbsorbContainer
{
    private static bool Prefix(NelM2Attacker Target, NelM2Attacker Publ) =>
        !MatchFlow.InMatchWorld || ReferenceEquals(Target, Publ);
}

[HarmonyPatch(typeof(EpManager), nameof(EpManager.applyEpDamage))]
internal static class Patch_MatchEpDamage
{
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(M2PrADmg), nameof(M2PrADmg.applyAbsorbDamage))]
internal static class Patch_MatchAbsorbDamage
{
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(XX.X), nameof(XX.X.SP_SENSITIVE), MethodType.Getter)]
internal static class Patch_MatchSensitivePresentation
{
    private static void Postfix(ref bool __result) { if (MatchFlow.InMatchWorld) __result = true; }
}

[HarmonyPatch(typeof(XX.X), nameof(XX.X.SENSITIVE), MethodType.Getter)]
internal static class Patch_MatchSensitive
{
    private static void Postfix(ref bool __result) { if (MatchFlow.InMatchWorld) __result = true; }
}
