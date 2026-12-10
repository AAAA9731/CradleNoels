using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(SceneGame), nameof(SceneGame.FixedUpdate))]
internal static class Patch_SceneGame_FixedUpdate
{
    private static bool Prefix() => !MatchClock.Running || MatchClock.Stepping;
}
