using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// Leaving the move of a spawn (to the list) finishes the placement; the game's own change still runs.
[HarmonyPatch(typeof(SmncStageEditor), nameof(SmncStageEditor.changeState))]
internal static class Patch_SimSmncStageEditor_changeState
{
    [HarmonyPrefix]
    private static bool Prefix(SmncStageEditor __instance, SmncStageEditor.STATE stt)
    {
        if (SimBattle.Active && SimBattlePanel.Placing && __instance.state == SmncStageEditor.STATE.MOVE && stt == SmncStageEditor.STATE.LIST)
            SimBattlePanel.Finish();
        return true;
    }
}
