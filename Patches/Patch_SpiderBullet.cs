using HarmonyLib;
using nel;

namespace CradleNoels.Patches;

// The spider reuses one magic ray for its barrage and recycles the bullet objects.
[HarmonyPatch(typeof(MgBsSpiderTrapShot.Bullet), nameof(MgBsSpiderTrapShot.Bullet.Init))]
internal static class Patch_SpiderBullet_Init
{
    private static void Postfix(MgBsSpiderTrapShot.Bullet __instance)
    {
        if (BossShotClashes.Active && EnemySync.IsHost) BossShotClashes.SpawnBullet(__instance);
    }
}

[HarmonyPatch(typeof(MgBsSpiderTrapShot), nameof(MgBsSpiderTrapShot.Cast))]
internal static class Patch_SpiderBullet_Cast
{
    private static void Prefix(MgBsSpiderTrapShot.Bullet B, out int __state)
    {
        __state = BossShotClashes.CurrentBullet;
        BossShotClashes.CurrentBullet = BossShotClashes.BulletId(B);
    }

    private static void Finalizer(int __state) => BossShotClashes.CurrentBullet = __state;
}
