using HarmonyLib;
using nel.mgm.smncr;
using CradleNoels.DataStruct;
using XX;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.runMain))]
    public class Patch_UiSmnCreator_runMain
    {
        [HarmonyPrefix]
        static void Prefix(UiSmnCreator __instance)
        {
            if (__instance.state == (UiSmnCreator.STATE)9 && IN.isMenuPD(1))
            {
                if (CNTools.SimBattleSyncHost == CNTools.LocalID)
                {
                    SimBattle battle = new()
                    {
                        Type = NotifySimBattleType.CloseHost
                    };
                    CNTools.SendNotifySimBattleToAllPeers(battle);
                    CNTools.SimBattleSyncHost = -1;
                }
                else
                {
                    SimBattle battle = new()
                    {
                        Type = NotifySimBattleType.DisconnectHost
                    };
                    CNTools.SendNotifySimBattleToAllPeers(battle);
                }
                UiMenuMul.BxSB.deactivate();
                __instance.changeState(UiSmnCreator.STATE.FILESEL);
                CNTools.SimBattleSyncList.Clear();
                CNTools.SimBattleReadyList.Clear();
            }
        }
    }
}
