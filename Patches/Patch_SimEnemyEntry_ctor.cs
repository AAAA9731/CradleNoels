using CradleNoels.Battle;
using HarmonyLib;
using m2d;
using nel;
using nel.mgm.smncr;
using XX;

namespace CradleNoels.Patches;

// A fresh save has nothing unlocked; in the simulator every enemy the file names is available.
[HarmonyPatch(typeof(EnemyEntry), MethodType.Constructor, typeof(NelM2DBase), typeof(UiEnemyDex.DefeatData), typeof(ENEMYID))]
internal static class Patch_SimEnemyEntry_ctor
{
    [HarmonyPostfix]
    private static void Postfix(EnemyEntry __instance)
    {
        if (!SimBattle.Active) return;
        if (__instance.unlock != UiSmncEnemyEditor.UNLK.INVALID) __instance.unlock = UiSmncEnemyEditor.UNLK.UNLOCK;
    }
}
