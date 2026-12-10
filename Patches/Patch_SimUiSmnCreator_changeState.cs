using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// Shows the simulator panel as its own creator state, keeps the host and guests from leaving by accident, and selects the last file.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.changeState))]
internal static class Patch_SimUiSmnCreator_changeState
{
    [HarmonyPrefix]
    private static bool Prefix(UiSmnCreator __instance, UiSmnCreator.STATE stt, ref bool __result)
    {
        if (!SimBattle.Active || !SimBattlePanel.Owns(__instance)) return true;
        var previous = __instance.state;
        if (previous == UiSmnCreator.STATE.SCREATE && stt != UiSmnCreator.STATE.SCREATE) SimBattlePanel.CancelPlacing();
        if (SimBattle.Applying) return true;

        bool leaving = stt == UiSmnCreator.STATE.OFFLINE && !__instance.M2D.transferring_game_stopping &&
            (previous == UiSmnCreator.STATE.FILESEL || previous == SimBattlePanel.State);
        if (leaving)
        {
            // Closing the file list goes back to the lobby; closing the lobby ends the match for the host, or leaves it for a guest.
            if (!SimBattle.IsHost) SimBattlePanel.AskLeave();
            else if (previous == UiSmnCreator.STATE.FILESEL) SimBattlePanel.ReturnPending = true;
            else SimBattlePanel.AskReturnToRoom();
            __result = false;
            return false;
        }
        if (stt == UiSmnCreator.STATE.FILESEL && SimBattle.IsHost) SimBattle.SelectLast(__instance);
        return true;
    }

    [HarmonyPostfix]
    private static void Postfix(UiSmnCreator __instance)
    {
        if (!SimBattle.Active || !SimBattlePanel.Owns(__instance)) return;
        if (__instance.state == SimBattlePanel.State) SimBattlePanel.Show();
        else SimBattlePanel.Hide();
    }
}
