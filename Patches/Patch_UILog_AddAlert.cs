using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(UILog), nameof(UILog.AddAlert))]
internal static class Patch_UILog_AddAlert
{
    private static void Postfix(string t, UILogRow.TYPE alert_type)
    {
        if (!string.IsNullOrWhiteSpace(t)) MatchFlow.BattleChat?.AddNotice(System.Text.RegularExpressions.Regex.Replace(t, "<[^>]*>", ""), alert_type.ToString());
    }
}
