using HarmonyLib;
using nel;
using m2d;
using UnityEngine;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(M2MapLayer), nameof(M2MapLayer.fineCheckFlag))]
internal static class Patch_BossArenaLayer
{
    private static void Postfix(M2MapLayer __instance, ref bool ___unloaded_)
    {
        var round = MatchFlow.CurrentRound;
        if (!___unloaded_ || round?.IsBoss != true ||
            __instance.Mp.key != round.Map.MapKey || __instance.name != round.Map.Layer) return;

        // Nusi's native summon layer is gated by story progress, which starts at zero in a match.
        ___unloaded_ = false;
        __instance.getLayerMeta().is_chip_arrangeable = false;
    }
}

[HarmonyPatch(typeof(M2PrSkill), nameof(M2PrSkill.magic_chant_completed), MethodType.Getter)]
internal static class Patch_ShadowChantCompleted
{
    // The native animator uses this flag to draw the charged orb on the tip of the cane.
    private static bool Prefix(M2PrSkill __instance, ref bool __result)
    {
        if (__instance.Pr is not ShadowNoel shadow) return true;
        __result = shadow.ChantCompleted;
        return false;
    }
}

[HarmonyPatch(typeof(M2LpPuzzExtender), nameof(M2LpPuzzExtender.initAction))]
internal static class Patch_ArenaVictoryGate
{
    private static void Postfix(M2LpPuzzExtender __instance, bool normal_map)
    {
        var field = MatchFlow.Field;
        if (!normal_map || !MatchFlow.Active || field == null || __instance.Mp.key != field.MapKey) return;
        var gate = new Rect(__instance.mapx, __instance.mapy, __instance.mapw, __instance.maph);
        if (!Opens(field.Bounds, field.SummonerKey, gate, __instance.Meta.GetS("open_summoner"))) return;

        // Same instant retraction as the native extender's entry_if_not branch. The
        // summoner still runs its encounter and independently determines actual victory.
        __instance.force_offline = true;
        __instance.OpenerSummon = null;
        __instance.Aentry_if_not = null;
        __instance.immediate_t = -1f;
        __instance.fineExtendState();
    }

    internal static bool Opens(Rect bounds, string summoner, Rect gate, string opener) =>
        !string.IsNullOrEmpty(opener) && (opener == summoner ||
            gate.xMin <= bounds.xMax && gate.xMax >= bounds.xMin && gate.yMin <= bounds.yMax && gate.yMax >= bounds.yMin);
}
