using HarmonyLib;
using nel;
using CradleNoels.DataStruct;

namespace CradleNoels.Patch
{
    [HarmonyPatch(typeof(MagicItem), nameof(MagicItem.Sleep))]
    public class Patch_MagicItem_Sleep
    {
        [HarmonyPostfix]
        static void Postfix()
        {
            if (DB.IsMainPR)
            {
                NotifyNoelMagic mg = new()
                {
                    Type = NotifyMagicTpe.Sleep
                };
                CNTools.SendMagicToAllPeers(CNTools.LocalID, mg);
            }
        }
    }
}
