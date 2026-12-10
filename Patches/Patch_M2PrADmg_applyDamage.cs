using CradleNoels.Battle;
using CradleNoels.Shadow;
using HarmonyLib;
using m2d;
using nel;

namespace CradleNoels.Patches;

// A hit on a remote player's puppet is reported to that player, whose own machine applies the damage to their real Noel.
// The puppet itself takes nothing: it has no portrait, which the game's damage code works on and fails without.
[HarmonyPatch(typeof(M2PrADmg), nameof(M2PrADmg.applyDamage),
    new[] { typeof(NelAttackInfo), typeof(HITTYPE), typeof(bool), typeof(string), typeof(bool), typeof(bool) },
    new[] { ArgumentType.Normal, ArgumentType.Ref, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Normal })]
internal static class Patch_M2PrADmg_applyDamage
{
    [HarmonyPrefix]
    private static bool Prefix(M2PrADmg __instance, NelAttackInfo Atk, ref int __result)
    {
        if (MatchFlow.IsSpectator(__instance.Pr) || (MatchFlow.InMatchWorld && Atk != null &&
            (Atk.is_grab_attack || Atk.attr is XX.MGATTR.GRAB or XX.MGATTR.ABSORB or XX.MGATTR.ABSORB_V or XX.MGATTR.STAB_V or XX.MGATTR.BITE_V or XX.MGATTR.ACME or XX.MGATTR.SPERMA or XX.MGATTR.PEE)))
        { __result = 0; return false; }
        if (!(__instance.Pr is ShadowNoel puppet))
        {
            // A replica's strikes are for show: the host's monster hits this player's puppet and reports it.
            if (Atk != null && (Atk.AttackFrom as NelEnemy ?? Atk.Caster as NelEnemy) is NelEnemy striker && EnemySync.IsReplica(striker))
            {
                __result = 0;
                return false;
            }
            // A puppet's own attacks and bombs are only for show here; the attacker's machine reports what they hit.
            if (Atk == null || !ShadowNoel.IsFromPuppet(Atk)) return true;
            __result = 0;
            return false;
        }
        __result = 0;
        // Only what the local player did counts. Another puppet's magic and the map's hazards also reach a puppet here,
        // and those are for the machines that own them.
        var local = ShadowNoels.LocalPlayer;
        if (Atk == null || local == null) return false;
        var enemy = Atk.AttackFrom as NelEnemy ?? ShadowNoel.OwnerOf(Atk) as NelEnemy;
        if (enemy != null) { __result = EnemySync.StrikePuppet(enemy, puppet, Atk); return false; }
        if (!(ReferenceEquals(ShadowNoel.OwnerOf(Atk), local) || ReferenceEquals(Atk.AttackFrom, local))) return false;
        // The numbers appear when the victim's machine says what the hit really did.
        __result = MatchFlow.ReportHit(puppet.ID, Atk, MatchFlow.DescribeHit(Atk, local, puppet)) ? 1 : 0;
        return false;
    }
}
