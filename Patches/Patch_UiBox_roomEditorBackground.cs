using HarmonyLib;
using nel;
using nel.title;
using CradleNoels.Title;

namespace CradleNoels.Patches;

// Focus updates restore the game's translucent gradient. Keep the editor's native
// colors and animated frame, but make the gradient opaque before drawing its mesh.
[HarmonyPatch(typeof(UiBox), nameof(UiBox.redrawBgExecute))]
internal static class Patch_UiBox_roomEditorBackground
{
    private static void Prefix(UiBox __instance)
    {
        if (!ReferenceEquals(__instance, TitleFlow.EditorBox)) return;
        var colors = __instance.Agrd_col;
        if (colors == null) return;
        for (int i = 0; i < colors.Length; i++) colors[i].a = 255;
    }
}
