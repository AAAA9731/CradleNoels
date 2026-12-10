using CradleNoels.Battle;
using HarmonyLib;
using nel;
using nel.mgm.smncr;
using XX;

namespace CradleNoels.Patches;

// The host's confirm opens the room's simulator panel instead of starting a fight in the game's own way.
[HarmonyPatch(typeof(UiSmncBattleConfirm), nameof(UiSmncBattleConfirm.fnClickSubmit))]
internal static class Patch_SimUiSmncBattleConfirm_fnClickSubmit
{
    [HarmonyPrefix]
    private static bool Prefix(UiSmncBattleConfirm __instance, aBtn B, ref bool __result)
    {
        if (!SimBattle.Active || !SimBattle.IsHost || B.title != "&&Smnc_start_battle_submit" || B.isLocked()) return true;
        SimBattle.Confirm(__instance);
        __result = true;
        return false;
    }
}
