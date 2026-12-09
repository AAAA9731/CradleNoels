using HarmonyLib;
using nel.title;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(SceneTitleTemp), nameof(SceneTitleTemp.changeState))]
    public class Patch_SceneTitleTemp_changeState
    {
        [HarmonyPostfix]
        static void Postfix(object __instance)
        {
            SceneTitleTemp stt = (SceneTitleTemp)__instance;
            if (DB.CNUIClicking && stt.state == SceneTitleTemp.STATE.DIFF_SELECT)
            {
                stt.BxDiff.destruct(true);
                stt.BxDiff = new UITitleMultiplayerConfirm(null, -4.25f, stt, 0, 2);
                DB.CNUIClicking = false;
            }
            if (stt.state == SceneTitleTemp.STATE.TOP)
            {
                DB.CNHostSelectSVD = false;
            }
        }
    }
}
