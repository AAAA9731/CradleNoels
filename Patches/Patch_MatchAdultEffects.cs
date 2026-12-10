using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using m2d;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch]
internal static class Patch_MatchAdultEffects
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PrEggManager), nameof(PrEggManager.applyEggPlantDamage));
        yield return AccessTools.Method(typeof(BetobetoManager), nameof(BetobetoManager.addTorned));
        yield return AccessTools.Method(typeof(M2PrAJuiceCon), nameof(M2PrAJuiceCon.checkNoelJuice));
        yield return AccessTools.Method(typeof(M2PrAJuiceCon), nameof(M2PrAJuiceCon.executeSplashNoelJuice));
    }

    private static bool Prefix() => !MatchFlow.InMatchWorld;
}

[HarmonyPatch(typeof(M2Ser), nameof(M2Ser.Add))]
internal static class Patch_MatchAdultStatus
{
    private static bool Prefix(M2Ser __instance, SER ser) =>
        !MatchFlow.InMatchWorld || __instance.Mv is not PR || ser is not
        (SER.SEXERCISE or SER.SHAMED or SER.SHAMED_SPLIT or SER.SHAMED_WET or SER.SHAMED_EP or SER.EGGED or SER.LAYING_EGG or
        SER.WORM_TRAPPED or SER.FRUSTRATED or SER.ORGASM_INITIALIZE or SER.ORGASM_AFTER or SER.ORGASM_STACK or SER.NEAR_PEE or
        SER.CLT_BROKEN or SER.MILKY or SER.EATEN);
}
