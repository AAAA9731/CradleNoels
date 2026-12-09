using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.changeState))]
    public class Patch_UiGameMenu_changeState
    {
        [HarmonyPrefix]
        static void Prefix()
        {
            UiMenuMul.BxP.deactivate();
            UiMenuMul.BxPD.deactivate();
        }
    }
}
