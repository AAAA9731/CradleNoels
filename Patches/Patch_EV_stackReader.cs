using CradleNoels.Battle;
using evt;
using HarmonyLib;

namespace CradleNoels.Patches;

// Story events are single-player: they freeze the world for the one player who triggered them, and the other players
// would run on without them. A match lets only the game's own set-up events (names starting with "__") through.
[HarmonyPatch(typeof(EV), nameof(EV.stackReader))]
internal static class Patch_EV_stackReader
{
    [HarmonyPrefix]
    private static bool Prefix(EvReader ER, ref EvReader __result)
    {
        if (!MatchFlow.InMatchWorld || ER == null) return true;
        bool setup = ER.name != null && ER.name.StartsWith("__");
        Plugin.Logger.LogInfo((setup ? "Event allowed in a match: " : "Event blocked in a match: ") + ER.name);
        if (setup) return true;
        __result = null;
        return false;
    }
}
