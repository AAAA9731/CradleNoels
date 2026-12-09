using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// Skills can be looked at but not turned on or off during a match.
[HarmonyPatch(typeof(UiSkillManageBox), nameof(UiSkillManageBox.fnClickCheckboxEnable))]
internal static class Patch_UiSkillManageBox_fnClickCheckboxEnable
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchRules.Refuses()) return true;
        __result = false;
        return false;
    }
}
