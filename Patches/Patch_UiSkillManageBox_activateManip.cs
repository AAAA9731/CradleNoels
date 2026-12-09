using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// The options of a skill are edited in this box; it does not open during a match.
[HarmonyPatch(typeof(UiSkillManageBox), "activateManip")]
internal static class Patch_UiSkillManageBox_activateManip
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchRules.Refuses()) return true;
        __result = false;
        return false;
    }
}
