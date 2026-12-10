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
    private static void Postfix(SummonerPlayer __instance, List<SmnEnemyKind> AKindL, ref SummonerPlayer.SPCntInfo CI)
    {
        EnemySync.Configure(__instance, AKindL);
        if (EnemySync.IsBossSummoner(__instance.Summoner))
        {
            __instance.Summoner.fatal_key = null;
            __instance.bgm_replace = MatchFlow.Field.Region == "forest" ? "BGM_battle_nusi" : "BGM_battle_spider";
        }
        if (!EnemySync.IsHostBossSummoner(__instance)) return;
        CI.max_enemy_count = EnemySync.ScaleBossCount(CI.max_enemy_count);
        if (CI.OEnemyCountMax == null) return;
        foreach (var pair in CI.OEnemyCountMax)
            if (!pair.Key.StartsWith("BOSS_", System.StringComparison.Ordinal)) pair.Value[0] = EnemySync.ScaleBossCount(pair.Value[0]);
    }
}

[HarmonyPatch(typeof(SummonerPlayer), nameof(SummonerPlayer.callFollowerEnemy))]
internal static class Patch_BossFollowers
{
    private static bool Prefix(SummonerPlayer __instance, ref int summonable, ref int __result, out XX.XorsMaker __state)
    {
        __state = null;
        // A guest's Boss spawns nobody: it acts on the host's result, and the followers arrive as replicas.
        if (EnemySync.IsBossSummoner(__instance.Summoner) && !EnemySync.IsHost)
        {
            __result = BossSync.TakeFollowers();
            return false;
        }
        if (EnemySync.IsHostBossSummoner(__instance))
        {
            if (summonable > 0) summonable = EnemySync.ScaleBossCount(summonable);
            // Only the host draws for the followers.
            __state = BossSync.Aside();
        }
        return true;
    }

    private static void Finalizer(XX.XorsMaker __state) => BossSync.Leave(__state);

    private static void Postfix(SummonerPlayer __instance, int __result)
    {
        if (EnemySync.IsHostBossSummoner(__instance)) BossSync.FollowersCalled(__result);
    }
}

[HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.getActvEffectType))]
internal static class Patch_BossOpeningFlash
{
    private static void Postfix(M2LpSummon __instance, ref M2LpSummon.ACTV_EFFECT __result)
    {
        if (EnemySync.IsBossSummoner(__instance.Reader)) __result = M2LpSummon.ACTV_EFFECT.EVENT;
    }
}

[HarmonyPatch(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.quitSummonAndAppear))]
internal static class Patch_NusiEntrance
{
    private static void Prefix(NelNBoss_Nusi __instance, out bool __state) =>
        __state = __instance.ATentacleL == null && EnemySync.IsBossSummoner(__instance.Summoner?.Summoner);

    private static void Postfix(NelNBoss_Nusi __instance, bool __state)
    {
        if (!__state || __instance.ATentacleL == null) return;
        __instance.playSndPos("nusivo_grawl");
        __instance.Mp.M2D.Cam.Qu.Vib(5f, 18f, 2f);
    }
}

[HarmonyPatch(typeof(MistManager), nameof(MistManager.addMistGenerator))]
internal static class Patch_BossMist
{
    private static void Postfix(MistManager.MistKind K, int amount, int mapx, int mapy, bool no_expand_rc, bool mergeable, int __result)
    {
        if (__result >= 0) EnemySync.PublishMist(K, amount, mapx, mapy, no_expand_rc, mergeable);
    }
}

[HarmonyPatch(typeof(SummonerPlayer), nameof(SummonerPlayer.initSummonedPre))]
internal static class Patch_BossHealth
{
    private static void Prefix(SummonerPlayer __instance, NelEnemy En) => EnemySync.ScaleBossHealth(__instance, En);
}

[HarmonyPatch]
internal static class Patch_SpiderHealthThresholds
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(DIFF), nameof(DIFF.boss_spider_lastattack_hp_max));
        yield return AccessTools.PropertyGetter(typeof(DIFF), nameof(DIFF.bsspider_damage_stack_for_danmaku));
    }

    private static void Postfix(ref int __result)
    {
        if (EnemySync.BossRound && MatchFlow.Field?.BossKey == "BOSS_SPIDER_0")
            __result = EnemySync.ScaleBossCount(__result);
    }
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
    // A guest's running Boss publishes its attacks, which some moves advance on; they still harm nobody here.
    private static bool Prefix(NelEnemy __instance) => !EnemySync.IsReplica(__instance) || BossSync.IsRunning(__instance);
}

[HarmonyPatch(typeof(NAI), nameof(NAI.AimPr), MethodType.Setter)]
internal static class Patch_EnemyRetarget
{
    private static void Prefix(NAI __instance, ref M2Attackable __0)
    {
        if (BossSync.HostTarget(__instance.En) is { } hosted) __0 = hosted;
        else if (__0 != null && EnemySync.IsOwner(__instance.En)) __0 = EnemySync.Nearest(__instance.En);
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
        // A guest's Boss runs the native code once it has appeared; other replicas only animate.
        if (!EnemySync.IsReplica(__instance) || BossSync.IsRunning(__instance)) return true;
        if (__originalMethod.Name == nameof(NelEnemy.runPre) && !BossSync.IsGuestPart(__instance))
            __instance.Anm?.runPre(0f);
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
