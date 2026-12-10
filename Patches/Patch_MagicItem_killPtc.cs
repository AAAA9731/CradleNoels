using HarmonyLib;
using nel;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.killPtc))]
internal static class Patch_MagicItem_killPtc
{
    private static void Prefix(MagicItem __instance, string s, bool kill_only_reader) => MagicWatch.Particle(__instance, MagicAction.StopParticle, s, detached: kill_only_reader);
}
