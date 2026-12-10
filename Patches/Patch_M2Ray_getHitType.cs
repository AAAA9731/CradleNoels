using HarmonyLib;
using m2d;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// A projectile can itself be run into. A puppet's passes through them: whether it clashed is its caster's to say.
[HarmonyPatch(typeof(M2Ray), nameof(M2Ray.getHitType))]
internal static class Patch_M2Ray_getHitType
{
    [HarmonyPrefix]
    static bool Prefix(M2Ray Ray, ref HITTYPE __result)
    {
        if (Ray.Caster is not ShadowNoel) return true;
        __result = HITTYPE.NONE;
        return false;
    }
}
