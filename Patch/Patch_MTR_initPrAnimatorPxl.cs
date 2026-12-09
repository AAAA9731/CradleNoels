using HarmonyLib;
using nel;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(MTR), nameof(MTR.initPrAnimatorPxl))]
    public class Patch_MTR_initPrAnimatorPxl
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            DB.PreloadResource = true;
            MTRExtension.LoadAllPxls();
            DB.PreloadResource = false;
        }
    }
}
