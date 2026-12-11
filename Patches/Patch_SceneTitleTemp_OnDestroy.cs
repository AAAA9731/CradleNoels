using HarmonyLib;
using nel.title;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(SceneTitleTemp), nameof(SceneTitleTemp.OnDestroy))]
internal static class Patch_SceneTitleTemp_OnDestroy
{
    [HarmonyPrefix]
    private static void Prefix(SceneTitleTemp __instance)
    {
        TitleFlow.ReleaseTitle(__instance);
    }
}
