using HarmonyLib;
using m2d;
using XX;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(PtcHolder), nameof(PtcHolder.PtcSTTimeFixed))]
internal static class Patch_PtcHolder_playerEffects
{
    private static bool Prefix(PtcHolder __instance, string ptc_key, PtcHolder.PTC_HOLD hold, PTCThread.StFollow follow, bool to_top)
    {
        EnemyEffects.Publish(__instance, ptc_key, MagicAction.ActorParticle, hold, follow, to_top);
        return PlayerParticles.Play(__instance, ptc_key, hold, follow, to_top);
    }
}

[HarmonyPatch(typeof(PtcHolder), nameof(PtcHolder.Var), new[] { typeof(string), typeof(double) })]
internal static class Patch_PtcHolder_playerVariables
{
    private static void Prefix(PtcHolder __instance, string var_name, double val)
    {
        EnemyEffects.Variable(__instance, var_name, val);
        PlayerParticles.Variable(__instance, var_name, val);
    }
}

[HarmonyPatch(typeof(PtcHolder), nameof(PtcHolder.killPtc), new[] { typeof(string), typeof(bool) })]
internal static class Patch_PtcHolder_stopPlayerEffect
{
    private static void Prefix(PtcHolder __instance, string s, bool kill_only_reader)
    {
        EnemyEffects.Publish(__instance, s, MagicAction.ActorStop, default, default, kill_only_reader);
        PlayerParticles.Stop(__instance, s, kill_only_reader);
    }
}
