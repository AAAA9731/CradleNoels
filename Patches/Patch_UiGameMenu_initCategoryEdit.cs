using CradleNoels.Battle;
using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patches;

// The game already treats a null result as "this page cannot be opened now".
[HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.initCategoryEdit))]
internal static class Patch_UiGameMenu_initCategoryEdit
{
    [HarmonyPrefix]
    private static bool Prefix(CATEG ct, ref UiGMC __result)
    {
        if (!MatchRules.Removes(ct)) return true;
        __result = null;
        return false;
    }
}
