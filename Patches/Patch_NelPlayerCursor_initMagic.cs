using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NelPlayerCursor), nameof(NelPlayerCursor.initMagic))]
internal static class Patch_NelPlayerCursor_initMagic
{
    [HarmonyPostfix]
    static void Postfix(NelPlayerCursor __instance, MagicItem _Mg)
    {
        if (__instance.Pr is not ShadowNoel noel) return;
        __instance.hold_aim = noel.MagicHoldAim;
        __instance.pre_hold_aim = noel.MagicHoldAim;
        __instance.fineAim0(_Mg);
    }
}
