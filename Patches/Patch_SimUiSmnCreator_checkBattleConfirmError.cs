using System.Collections.Generic;
using CradleNoels.Battle;
using HarmonyLib;
using nel.mgm.smncr;

namespace CradleNoels.Patches;

// A room without enemies (PvP) can still run the simulator: the file's "no enemy" alert does not block it.
[HarmonyPatch(typeof(UiSmnCreator), nameof(UiSmnCreator.checkBattleConfirmError))]
internal static class Patch_SimUiSmnCreator_checkBattleConfirmError
{
    [HarmonyPostfix]
    private static void Postfix(List<string> Aerror_key, ref bool cannot_open, ref uint __result)
    {
        if (!SimBattle.Active || SimBattle.Session.Room.Settings.UsesEnemies) return;
        int index = Aerror_key.IndexOf("Smnc_alert_no_enemy");
        if (index < 0) return;
        Aerror_key.RemoveAt(index);
        // Bits index the alert list: drop the bit of the removed alert and shift the later ones down.
        uint low = __result & ((1u << index) - 1u);
        uint high = (__result >> (index + 1)) << index;
        __result = low | high;
        int invalid = Aerror_key.IndexOf("Smnc_alert_invalid_start");
        cannot_open = invalid >= 0 && (__result & (1u << invalid)) != 0;
    }
}
