using CradleNoels.Battle;
using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// The game menu stays shut while the simulation is being set up: its keys would open it over the lobby.
// The battle itself keeps the menu, like any other match.
[HarmonyPatch(typeof(NelM2DBase), nameof(NelM2DBase.menu_open), MethodType.Setter)]
internal static class Patch_SimNelM2DBase_menu_open
{
    [HarmonyPrefix]
    private static bool Prefix(NelM2DBase.MENU_OPEN value) =>
        value == NelM2DBase.MENU_OPEN.NONE || !SimBattle.Active || SimBattle.Applied || SimBattle.Applying;
}
