using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// The battle point's reward list reads as empty during a match.
[HarmonyPatch(typeof(EnemySummoner), nameof(EnemySummoner.getItemReelVector))]
internal static class Patch_MatchReelList
{
    private static void Postfix(ref ReelManager.ItemReelDrop[] __result)
    {
        if (MatchFlow.InMatchWorld) __result = null;
    }
}
