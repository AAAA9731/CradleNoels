using HarmonyLib;
using nel.mgm.smncr;
using CradleNoels.DataStruct;
using XX;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(UiSmncBattleConfirm), nameof(UiSmncBattleConfirm.fnClickSubmit))]
    public class Patch_UiSmncBattleConfirm_fnClickSubmit
    {
        [HarmonyPrefix]
        static bool Prefix(UiSmncBattleConfirm __instance, aBtn B)
        {
            CNTools.USBCB = B;
            if (DB.MainPR.Mp.key != "school_in_garage")
            {
                return true;
            }
            if (CNTools.SimBattleSyncHost != -1 && B.title == "&&Smnc_start_battle_submit")
            {
                B.SetLocked(true);
                return true;
            }
            else
            {
                if (DB.IsMultiplayer && B.title == "&&Smnc_start_battle_submit")
                {
                    SimBattle battle = new()
                    {
                        Type = NotifySimBattleType.StartHost
                    };
                    CNTools.SendNotifySimBattleToAllPeers(battle);
                    SimBattle battle1 = new()
                    {
                        Type = NotifySimBattleType.ConnectHost
                    };
                    CNTools.SendNotifySimBattleToAllPeers(battle1);
                    CNTools.SimBattleSyncHost = CNTools.LocalID;
                    CNTools.SimBattleReady = true;
                    __instance.deactivate();
                    __instance.Con.changeState((UiSmnCreator.STATE)9);
                    return false;
                }
                else
                {
                    return true;
                }
            }
        }
    }
}
