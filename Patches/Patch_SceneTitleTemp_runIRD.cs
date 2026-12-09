using HarmonyLib;
using nel;
using nel.title;
using CradleNoels.Title;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(SceneTitleTemp), nameof(SceneTitleTemp.runIRD))]
internal static class Patch_SceneTitleTemp_runIRD
{
    [HarmonyPostfix]
    private static void Postfix(SceneTitleTemp __instance)
    {
        TitleFlow.AfterTitleFrame(__instance);
    }
}
