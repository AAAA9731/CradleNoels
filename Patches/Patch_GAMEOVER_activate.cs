using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Prevent creation of the base game's give-up screen and its event runner in PvP worlds.
[HarmonyPatch]
internal static class Patch_GAMEOVER_activate
{
    private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(GAMEOVER), nameof(GAMEOVER.activate));
        yield return AccessTools.Method(typeof(GAMEOVER), nameof(GAMEOVER.recheckAll));
        yield return AccessTools.Method(typeof(GAMEOVER), nameof(GAMEOVER.forceActivateFromEvent));
    }

    private static bool Prefix() => !MatchFlow.InMatchWorld;
}
