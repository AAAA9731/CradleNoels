using HarmonyLib;
using nel;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(MagicItem), nameof(MagicItem.calcAimPos))]
    public class Patch_MagicItem_calcAimPos
    {
        [HarmonyPostfix]
        static void Postfix(object __instance)
        {
            MagicItem item = (MagicItem)__instance;
            if (DB.MNBridge.TryGetValue(item, out var noel))
            {
                item.aim_agR = noel.MagicAgR;
            }
        }
    }
}
