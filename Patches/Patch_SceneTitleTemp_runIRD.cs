using HarmonyLib;
using nel.title;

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
