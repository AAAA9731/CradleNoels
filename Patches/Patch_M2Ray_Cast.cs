using HarmonyLib;
using m2d;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// What a puppet casts must not run into anyone on this machine: characters stand elsewhere on the caster's, so its magic
// would go off here and not there. Nor may a projectile or shield here break or turn it. Walls still stop it; what it
// really ran into arrives from the caster (see MagicReplay).
[HarmonyPatch(typeof(M2Ray), nameof(M2Ray.Cast))]
internal static class Patch_M2Ray_Cast
{
    private const HITTYPE Characters = HITTYPE.PR | HITTYPE.EN;

    [HarmonyPrefix]
    static void Prefix(M2Ray __instance, ref (HITTYPE removed, HITTYPE added) __state)
    {
        if (__instance.Caster is not ShadowNoel) return;
        // Drop what other rays here did to it since its last test; TARGET_CHECKER keeps it from clashing with them now.
        __instance.hittype &= ~HITTYPE._TEMP_REFLECT;
        __state = (__instance.hittype & Characters, HITTYPE.TARGET_CHECKER & ~__instance.hittype);
        __instance.hittype = (__instance.hittype & ~Characters) | __state.added;
    }

    [HarmonyFinalizer]
    static void Finalizer(M2Ray __instance, (HITTYPE removed, HITTYPE added) __state)
    {
        __instance.hittype = (__instance.hittype & ~__state.added) | __state.removed;
    }
}
