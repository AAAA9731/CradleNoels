using HarmonyLib;
using nel.gm;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(UiGameMenu), nameof(UiGameMenu.appearCategory))]
    internal class Patch_UiGameMenu_appearCategory
    {
        [HarmonyPrefix]
        // Closes the mod's popup on every category change; the categories themselves are managed by CradleLoader.
        private static void Prefix()
        {
            UiMenuMul.BxP.deactivate();
        }
    }
}
