using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(SceneGame), nameof(SceneGame.runIRD))]
internal static class Patch_SceneGame_runIRD
{
    private static bool Prefix(SceneGame __instance, ref bool __result)
    {
        if (MatchClock.Stepping || !MatchClock.Running) return true;
        if (!MatchFlow.Settled) MatchClock.Step(__instance);
        __result = true;
        return false;
    }
}
