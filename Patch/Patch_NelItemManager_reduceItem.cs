using HarmonyLib;
using nel;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(NelItemManager), nameof(NelItemManager.reduceItem))]
    public class Patch_NelItemManager_reduceItem
    {
        [HarmonyPostfix]
        static void Postfix(NelItem Itm, int count, int grade)
        {
            if (!DB.IsMultiplayer)
            {
                return;
            }
            string id = Itm.key;
            CNTools.SendLoseItemToAllPeers(id, count, grade);
        }
    }
}
