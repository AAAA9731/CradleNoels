using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// A match gives only what the room gives: a defeated enemy leaves no item.
[HarmonyPatch(typeof(NelEnemy), nameof(NelEnemy.ExecuteDropItem))]
internal static class Patch_MatchEnemyDrop
{
    private static bool Prefix(ref NelItemManager.NelItemDrop __result)
    {
        if (!MatchFlow.InMatchWorld) return true;
        __result = null;
        return false;
    }
}
