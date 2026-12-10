using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CradleNoels.Battle;
using HarmonyLib;
using m2d;
using nel;
using XX;

namespace CradleNoels.Patches;

// The hooks of BossSync: where the Boss decides, what its decisions touch, and its random stream.

[HarmonyPatch]
internal static class Patch_BossDecision
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NAI), nameof(NAI.considerAwakeLogicBase));
        yield return AccessTools.Method(typeof(NAI), nameof(NAI.considerSleepLogicBase));
    }

    private static bool Prefix(NAI __instance, ref bool __result, out (bool Opened, XorsMaker Previous) __state)
    {
        __state = default;
        if (BossSync.IsGuestPart(__instance.En))
        {
            __result = false;
            return false;
        }
        bool opened = BossSync.OpenDecision(__instance.En, out var previous);
        __state = (opened, previous);
        return true;
    }

    private static void Finalizer((bool Opened, XorsMaker Previous) __state)
    {
        if (__state.Opened) BossSync.CloseDecision(__state.Previous);
    }
}

[HarmonyPatch(typeof(NAI), nameof(NAI.AddTicket))]
internal static class Patch_BossTicketAdded
{
    private static void Postfix(NAI __instance, NaTicket __result) => BossSync.TicketAdded(__instance.En, __result);
}

[HarmonyPatch(typeof(NAI), nameof(NAI.fineTargetPosition))]
internal static class Patch_BossTargetPosition
{
    private static void Postfix(NAI __instance) => BossSync.FineTarget(__instance);
}

[HarmonyPatch]
internal static class Patch_BossTicketStart
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.readTicket));
    private static void Prefix(NelEnemy __instance, NaTicket __0) => BossSync.TicketStarting(__instance, __0);
}

[HarmonyPatch]
internal static class Patch_BossStateChange
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(nameof(NelEnemy.changeState))
        .Where(m => m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(NelEnemy.STATE));
    private static void Prefix(NelEnemy __instance, NelEnemy.STATE __0, out XorsMaker __state) =>
        __state = BossSync.StateChanging(__instance, __0);
    private static void Finalizer(XorsMaker __state) => BossSync.EndReplay(__state);
}

[HarmonyPatch]
internal static class Patch_BossRandom
{
    private static IEnumerable<MethodBase> TargetMethods() =>
        EnemyMethods.Overrides(nameof(NelEnemy.runPre), nameof(NelEnemy.runPhysics), nameof(NelEnemy.runPost));
    private static void Prefix(NelEnemy __instance, out XorsMaker __state) => __state = BossSync.Enter(__instance);
    private static void Finalizer(XorsMaker __state) => BossSync.Leave(__state);
}

[HarmonyPatch]
internal static class Patch_BossDamageDecisions
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        // Pinned: the base class has a shorter applyDamage of the same name.
        var signature = new[] { typeof(NelAttackInfo), typeof(HITTYPE).MakeByRefType(), typeof(bool) };
        foreach (var type in new[] { typeof(NelNBoss_Nusi), typeof(NelNBossSpider), typeof(NelNNusiTentacle), typeof(NelNNusiCage) })
            yield return AccessTools.DeclaredMethod(type, nameof(NelEnemy.applyDamage), signature);
    }

    private static void Prefix(NelEnemy __instance, out (bool Opened, XorsMaker Previous) __state)
    {
        bool opened = BossSync.OpenDamage(__instance, out var previous);
        __state = (opened, previous);
    }

    private static void Finalizer((bool Opened, XorsMaker Previous) __state)
    {
        if (__state.Opened) BossSync.CloseDamage(__state.Previous);
    }
}

// Reactions that a guest cannot reach by itself, each sent as one event.
[HarmonyPatch]
internal static class Patch_NusiReactions
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.initFaintStun));
        yield return AccessTools.DeclaredMethod(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.initBurstStunPhase));
        yield return AccessTools.DeclaredMethod(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.faintCounterExecuteChecking));
    }

    private static void Prefix(NelNBoss_Nusi __instance, MethodBase __originalMethod, out (bool Opened, XorsMaker Previous) __state)
    {
        __state = default;
        BossEventKind kind;
        if (__originalMethod.Name == nameof(NelNBoss_Nusi.initFaintStun)) kind = BossEventKind.FaintStun;
        else if (__originalMethod.Name == nameof(NelNBoss_Nusi.initBurstStunPhase))
        {
            if (!__instance.isFaintCounter()) return;
            kind = BossEventKind.BurstStun;
        }
        else
        {
            if (__instance.state != NelEnemy.STATE.DAMAGE || __instance.walk_st < 3 || __instance.walk_st >= 100) return;
            kind = BossEventKind.Counter;
        }
        bool opened = BossSync.OpenReaction(__instance, kind, out var previous);
        __state = (opened, previous);
    }

    private static void Finalizer((bool Opened, XorsMaker Previous) __state)
    {
        if (__state.Opened) BossSync.CloseReaction(__state.Previous);
    }
}

[HarmonyPatch]
internal static class Patch_BossAppeared
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.quitSummonAndAppear));
        yield return AccessTools.Method(typeof(NelNBossSpider), nameof(NelNBossSpider.quitSummonAndAppear));
    }

    private static void Postfix(NelEnemy __instance) => BossSync.Appeared(__instance);
}

[HarmonyPatch(typeof(NelNBossSpider), nameof(NelNBossSpider.switchMode))]
internal static class Patch_SpiderMode
{
    private static void Prefix(NelNBossSpider __instance, NelNBossSpider.MTYPE __0, bool __1, out XorsMaker __state) =>
        __state = BossSync.ModeSwitching(__instance, (int)__0, __1);
    private static void Finalizer(XorsMaker __state) => BossSync.EndReplay(__state);
}

[HarmonyPatch(typeof(NelNBossSpider), nameof(NelNBossSpider.bunzeeShake))]
internal static class Patch_SpiderShake
{
    private static void Prefix(NelNBossSpider __instance, float __0, float __1, out XorsMaker __state) =>
        __state = BossSync.Shaking(__instance, __0, __1);
    private static void Finalizer(XorsMaker __state) => BossSync.EndReplay(__state);
}
