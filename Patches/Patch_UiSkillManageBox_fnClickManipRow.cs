using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(UiSkillManageBox), "fnClickManipRow")]
internal static class Patch_UiSkillManageBox_fnClickManipRow
{
    [HarmonyPrefix]
    private static bool Prefix(ref bool __result)
    {
        if (!MatchRules.Refuses()) return true;
        __result = false;
        return false;
    }
}
