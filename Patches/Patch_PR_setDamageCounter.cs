using HarmonyLib;
using m2d;
using nel;
using CradleNoels.Battle;
using CradleNoels.Shadow;

namespace CradleNoels.Patches;

// Whatever hurts the local player (another player, an enemy, spikes) pops up a number; the others show the same on the puppet.
[HarmonyPatch(typeof(PR), nameof(PR.setDamageCounter))]
internal static class Patch_PR_setDamageCounter
{
    [HarmonyPostfix]
    static void Postfix(PR __instance, int delta_hp, int delta_mp, M2DmgCounterItem.DC ef)
    {
        if (MatchFlow.Active && __instance == ShadowNoels.LocalPlayer) MatchFlow.ReportDamage(delta_hp, delta_mp, ef);
    }
}
