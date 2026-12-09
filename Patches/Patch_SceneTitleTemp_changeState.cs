using HarmonyLib;
using nel;
using nel.title;
using CradleNoels.Title;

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
