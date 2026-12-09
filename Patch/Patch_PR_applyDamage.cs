using HarmonyLib;
using m2d;
using nel;
using CradleNoels.SN;

namespace CradleNoels.Patch
{//NelAttackInfo Atk, ref HITTYPE add_hittype, bool force
    [HarmonyPatch(typeof(PR), nameof(PR.applyDamage), [typeof(NelAttackInfo), typeof(HITTYPE), typeof(bool)], [ArgumentType.Normal, ArgumentType.Ref, ArgumentType.Normal])]
    public class Patch_PR_applyDamage
    {
        [HarmonyPrefix]
        static void Prefix(object __instance, NelAttackInfo Atk, bool force)
        {
            if (__instance is ShadowNoel noel)
            {
                noel.OnNoelDamage?.Invoke(noel.ID, new()
                {
                    Hp = Atk._hpdmg,
                    Mp = Atk._mpdmg
                });
            }
        }
    }
}
