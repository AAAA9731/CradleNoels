using HarmonyLib;
using nel;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(MagicItem), nameof(MagicItem.killEffect))]
internal static class Patch_MagicItem_killEffect
{
    private static void Prefix(MagicItem __instance) => MagicWatch.Particle(__instance, MagicAction.ClearParticles);
}
