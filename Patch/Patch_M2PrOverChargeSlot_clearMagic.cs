using HarmonyLib;
using nel;
using CradleNoels.DataStruct;

namespace CradleNoels.Patch
{
    // clearMagic(magic, consume, reawake): reawaking a sleeping magic still clears it first, so Kill is sent either way.
    [HarmonyPatch(typeof(M2PrOverChargeSlot), nameof(M2PrOverChargeSlot.clearMagic), [typeof(MagicItem), typeof(bool), typeof(bool)])]
    public class Patch_M2PrOverChargeSlot_clearMagic
    {
        static void Postfix(object __instance)
        {
            M2PrOverChargeSlot slot = (M2PrOverChargeSlot)__instance;
            if (slot.Pr is PRNoel)
            {
                NotifyNoelMagic mg = new()
                {
                    Type = NotifyMagicTpe.Kill
                };
                CNTools.SendMagicToAllPeers(CNTools.LocalID, mg);
            }
        }
    }
}
