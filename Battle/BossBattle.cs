using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using nel;
using nel.smnp;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

internal static class BossBattle
{
    internal static void Configure(SummonerPlayer summoner, List<SmnEnemyKind> kinds, string key, float scale)
    {
        var boss = kinds.FirstOrDefault(k => k.enemyid == key);
        // The native kind carries the spawn point, splitter and follower rules.
        if (boss == null) return;
        kinds.RemoveAll(k => k != boss && (k.enemyid == key || k.EnemyDesc.EnemyType?.IsSubclassOf(typeof(NelEnemyBoss)) == true));
        boss.def_count = 1;
        boss.count_add_weight = 0f;
        boss.DupeConnect = null;
        int Count(int n) => Mathf.CeilToInt(n * scale);
        summoner.max_enemy_appear_whole = Math.Max(1, Count(summoner.max_enemy_appear_whole));
        foreach (var kind in kinds)
            if (kind != boss) kind.def_count = Count(kind.def_count);
        foreach (var pair in summoner.OMaxEnemyAppear.ToArray())
        {
            if (pair.Value.isSame(boss, pair.Key)) continue;
            summoner.OMaxEnemyAppear[pair.Key] = new EnAppearMax(Count(pair.Value.max), pair.Value.id_strict, pair.Value.is_od);
        }
    }

    internal static bool IsBossPart(NelEnemy enemy) => enemy is NelEnemyBoss or NelNNusiCage or NelNNusiTentacle;

    internal static NelEnemy FindPart(NelNBoss_Nusi nusi, int part) =>
        part == 0 ? nusi.EnCage : nusi.AEnTentacle?.ElementAtOrDefault(part - 1);

    internal static void AttachReplica(NelEnemyBoss boss, RoomBattlefield field)
    {
        // The native camera tracker frames the Boss with each local player.
        if (boss.Mp.getLayer(field.Layer)?.getLabelPoint(field.Label) is not M2LpSummon point ||
            point.Reader.getPlayer() is not SummonerPlayer summoner) return;
        boss.Summoner = summoner;
        summoner.FocusFixer ??= new M2CamFixerForMover(boss.Mp, point);
        summoner.FocusFixer.Add(boss);
    }
}
