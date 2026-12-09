using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

// The map, the bench and saving/loading are not available in a match: their buttons stay in the list but are disabled,
// the same way the game greys out something that cannot be used now.
[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.remakeLeftCategories))]
internal static class Patch_UiGameMenu_remakeLeftCategories
{
    [HarmonyPostfix]
    private static void Postfix(UiGameMenu __instance)
    {
        if (!MatchFlow.InMatchWorld) return;
        for (int i = 0; i < (int)CATEG._MAX; i++)
        {
            if (MatchRules.Removes((CATEG)i)) __instance.BxCategory.getBtn("categ_" + i)?.SetLocked(true);
        }
    }
}
