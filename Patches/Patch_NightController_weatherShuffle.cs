using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(NightController), nameof(NightController.weatherShuffle))]
internal static class Patch_NightController_weatherShuffle
{
    private static bool Prefix(NightController __instance) => !MapWeather.Overrides(__instance);
}
