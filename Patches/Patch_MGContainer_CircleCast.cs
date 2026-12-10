using HarmonyLib;
using nel;
using m2d;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MGContainer), nameof(MGContainer.CircleCast))]
internal static class Patch_MGContainer_CircleCast
{
    private static bool Prefix(MagicItem Mg, ref HITTYPE __result)
    {
        if (Mg.Caster is not ShadowNoel && !(Mg.Caster is M2ShieldHitable h && h.Sld.Mv is ShadowNoel)) return true;
        __result = HITTYPE.NONE;
        return false;
    }
}
