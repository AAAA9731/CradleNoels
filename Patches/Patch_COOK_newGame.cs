using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// The game scene resets the new game's first map while it starts up, after the title screen has chosen it. While a match is
// being started, the first map is the battlefield, which also skips the opening that plays in the default map.
[HarmonyPatch(typeof(COOK), nameof(COOK.newGame))]
internal static class Patch_COOK_newGame
{
    [HarmonyPostfix]
    private static void Postfix() => MatchFlow.ApplyFirstMap();
}
