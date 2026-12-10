using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Some monsters also have ordinary strikes under PUNCH tickets. Filter the individual attack routines.
[HarmonyPatch]
internal static class Patch_MatchGrabMoves
{
    private static IEnumerable<MethodBase> TargetMethods() => EnemyMethods.Overrides(
        "runGrabAttack", "runPunch0_Grab", "runOdGrab", "runCapturePunch", "runPunch_Licking", "runPunch_Tongue",
        "runPunch2_Grab", "runPunchAbsorb", "runPunchGrabMaden", "runHeadAbsorb", "runEventAbsorb0", "runEventAbsorb1",
        "runMag_FaintTentacle", "runBackstep_FaintTentacleEnd");

    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

// Nusi answers a hit on its open cage by catching the player, and only a burst out of that hold knocks it down.
// Nobody can be caught in a match, so the hit knocks it down at once.
[HarmonyPatch(typeof(NelNBoss_Nusi), nameof(NelNBoss_Nusi.runDamageSmall))]
internal static class Patch_MatchNusiKnockdown
{
    private static bool Prefix(NelNBoss_Nusi __instance, ref bool __result)
    {
        // The answering hit sets walk_st to 100; the native steps from there lead to the catch.
        if (!MatchFlow.InMatchWorld || __instance.walk_st < 100 || !__instance.isFaintCounter()) return true;
        __instance.initBurstStunPhase(null);
        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(NelNSlime), nameof(NelNSlime.runSlimeJump))]
internal static class Patch_MatchSlimeGrab
{
    private static bool Prefix(NaTicket Tk) => !MatchFlow.InMatchWorld || Tk.type != NAI.TYPE.PUNCH_0;
}

[HarmonyPatch(typeof(PR), nameof(PR.initAbsorb))]
internal static class Patch_MatchGrabStart
{
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(PR), nameof(PR.canApplyAbrosb))]
internal static class Patch_MatchGrabEligibility
{
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(M2LpSummon), nameof(M2LpSummon.openSummoner))]
internal static class Patch_MatchSummonPoint
{
    private static bool Prefix(M2LpSummon __instance)
    {
        if (!MatchFlow.InMatchWorld) return true;
        var room = MatchFlow.BattleChat?.Room;
        return MatchFlow.Fighting && room?.Settings.UsesEnemies == true && MatchFlow.CurrentRound?.Enemies?.Count != 0 &&
            __instance.Reader.key == MatchFlow.Field?.SummonerKey &&
            (EnemySync.BossRound || room.Settings.SpawnMode != EnemySpawnMode.StarterOnly || room.IsHost);
    }
}
