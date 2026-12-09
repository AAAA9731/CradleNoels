using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Pure PvP has no mana plants: they are never made pickable, so they cannot start a fight.
[HarmonyPatch(typeof(NelChipManaWeed), nameof(NelChipManaWeed.initAction))]
internal static class Patch_NelChipManaWeed_initAction
{
    [HarmonyPrefix]
    private static bool Prefix() => !MatchFlow.NoEnemies;
}
