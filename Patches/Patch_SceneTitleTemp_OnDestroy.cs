using HarmonyLib;
using nel;
using nel.title;
using CradleNoels.Title;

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
