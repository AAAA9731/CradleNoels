using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(UiSmncBattleConfirm), nameof(UiSmncBattleConfirm.activate))]
    public class Patch_UiSmncBattleConfirm_activate
    {
        [HarmonyPrefix]
        static void Prefix(UiSmncBattleConfirm __instance, SmncFile _CurFile)
        {
            UiMenuMul.BxSSI.deactivate();
            CNTools.USBC = __instance;
            CNTools.CurSimFile = _CurFile;
            if (CNTools.SpawnDic.ContainsKey(-1))
            {
                CNTools.SpawnDic[-1] = new(CNTools.CurSimFile.Astgo[0].x, CNTools.CurSimFile.Astgo[0].y);
            }
            else
            {
                CNTools.SpawnDic.Add(-1, new(CNTools.CurSimFile.Astgo[0].x, CNTools.CurSimFile.Astgo[0].y));
            }
        }
    }
}
