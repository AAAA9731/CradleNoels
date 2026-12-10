using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.run))]
internal static class Patch_MagicItem_run
{
    // Guard native skill paths that try to spawn a second gameplay object from the puppet's pose.
    private static bool Prefix(MagicItem __instance, float __0, ref bool __result, out (int? phase, MagicItem previous, int cast) __state)
    {
        __state = (null, BossShotClashes.CurrentMagic, BossShotClashes.CurrentCast);
        if (BossShotClashes.Active)
        {
            BossShotClashes.CurrentMagic = __instance;
            BossShotClashes.CurrentCast = 0;
        }
        // A guest's Boss casts as the host's does, but its projectiles are the host's, replayed.
        // The game runs a new magic once at zero time while creating it, which makes the ray its caster goes on to use.
        if (__0 != 0f && __instance.Caster is NelEnemy boss && BossSync.IsGuestPart(boss) && !BossSync.GuestRuns(boss, __instance.kind))
        {
            if (!__instance.killed)
            {
                __instance.exploded = true;
                __instance.kill(-1f);
            }
            __result = false;
            return false;
        }
        var owner = __instance.Caster is M2ShieldHitable shield ? shield.Sld.Mv : __instance.Caster as m2d.M2Mover;
        if (owner is not ShadowNoel && !(owner is PR pr && MatchFlow.IsSpectator(pr)))
        {
            if (!__instance.killed && MagicWatch.Owned(__instance))
            {
                __state.phase = __instance.phase;
                MagicWatch.Observe(__instance, false);
            }
            return true;
        }
        if (!MagicEvent.Supported(__instance.kind)) return true;
        if (!__instance.killed)
        {
            __instance.exploded = true;
            __instance.kill(-1f);
        }
        __result = false;
        return false;
    }

    private static void Postfix(MagicItem __instance, (int? phase, MagicItem previous, int cast) __state)
    {
        if (__state.phase.HasValue && !__instance.killed && __state.phase.Value != __instance.phase) MagicWatch.Observe(__instance, true);
    }

    [HarmonyFinalizer]
    private static void Finalizer((int? phase, MagicItem previous, int cast) __state)
    {
        BossShotClashes.CurrentMagic = __state.previous;
        BossShotClashes.CurrentCast = __state.cast;
    }
}
