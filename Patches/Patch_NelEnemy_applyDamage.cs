using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// What a puppet casts or swings is only for show; the damage to enemies is dealt on the attacker's own machine.
[HarmonyPatch]
internal static class Patch_NelEnemy_applyDamage
{
    private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
        System.Linq.Enumerable.Where(EnemyMethods.Overrides(nameof(NelEnemy.applyDamage)), m => m.GetParameters().Length == 3 && m.GetParameters()[1].ParameterType == typeof(HITTYPE).MakeByRefType());

    [HarmonyPrefix]
    static bool Prefix(NelEnemy __instance, NelAttackInfo __0, ref int __result, out bool __state)
    {
        var Atk = __0;
        __state = EnemySync.IsOwner(__instance) && __instance.is_alive;
        if (EnemySync.IsReplica(__instance)) { __result = EnemySync.StrikeReplica(__instance, Atk); return false; }
        if (Atk == null || EnemySync.ApplyingRemoteHit || !ShadowNoel.IsFromPuppet(Atk)) return true;
        __result = 0;
        return false;
    }

    static void Postfix(NelEnemy __instance, NelAttackInfo __0, bool __state) => EnemySync.Credit(__instance, __0, __state);
}
