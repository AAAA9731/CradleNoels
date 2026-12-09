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
        if (!(__instance.Pr is ShadowNoel puppet)) return true;
        if (Atk != null && MatchFlow.ReportHit(puppet.ID, Atk._hpdmg, Atk._mpdmg))
        {
            // The attacker sees the hit land: the puppet flashes and the damage numbers pop up, as on any hit character.
            try
            {
                puppet.DMGE.TeSetDmgBlink(Atk.attr, 30f, 0.9f);
                puppet.setDamageCounter(-Atk._hpdmg, -Atk._mpdmg);
            }
            catch (System.Exception ex)
            {
                Plugin.Logger.LogDebug("Showing a hit on a puppet: " + ex.Message);
            }
        }
        __result = 0;
        return false;
    }
}
