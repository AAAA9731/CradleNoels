using HarmonyLib;
using nel;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.PtcST))]
internal static class Patch_MagicItem_PtcST
{
    private static void Prefix(MagicItem __instance, string ptc_key, PTCThread.StFollow _follow, bool do_not_kill_on_release) => MagicWatch.Particle(__instance, MagicAction.Particle, ptc_key, _follow, do_not_kill_on_release);
}
