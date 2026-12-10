using HarmonyLib;
using m2d;
using System.Collections.Generic;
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
    static void Prefix(M2Ray __instance, ref (HITTYPE removed, HITTYPE added, List<M2Ray> rays) __state)
    {
        __state.rays = BossShotClashes.BeforeCast(__instance);
        if (__instance.Caster is not ShadowNoel) return;
        // Drop what other rays here did to it since its last test; TARGET_CHECKER keeps it from clashing with them now.
        __instance.hittype &= ~HITTYPE._TEMP_REFLECT;
        __state.removed = __instance.hittype & Characters;
        __state.added = HITTYPE.TARGET_CHECKER & ~__instance.hittype;
        __instance.hittype = (__instance.hittype & ~Characters) | __state.added;
    }

    [HarmonyPostfix]
    static void Postfix(M2Ray __instance) => BossShotClashes.CheckLocal(__instance);

    [HarmonyFinalizer]
    static void Finalizer(M2Ray __instance, (HITTYPE removed, HITTYPE added, List<M2Ray> rays) __state)
    {
        __instance.hittype = (__instance.hittype & ~__state.added) | __state.removed;
        if (__state.rays != null) __instance.ACohitableCheck = __state.rays;
    }
}
