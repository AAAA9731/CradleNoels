using HarmonyLib;
using nel.title;

namespace CradleNoels.Patches;

[HarmonyPatch(typeof(SceneTitleTemp), nameof(SceneTitleTemp.changeState))]
internal static class Patch_SceneTitleTemp_changeState
{
    [HarmonyPostfix]
    private static void Postfix(SceneTitleTemp __instance)
    {
        TitleFlow.AfterStateChanged(__instance);
    }
}
