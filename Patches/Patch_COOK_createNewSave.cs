using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Manual saves are refused for the same reason as autosaves: a match is not a save game.
[HarmonyPatch(typeof(COOK), nameof(COOK.createNewSave))]
internal static class Patch_COOK_createNewSave
{
    [HarmonyPrefix]
    private static bool Prefix() => !MatchFlow.InMatchWorld;
}
