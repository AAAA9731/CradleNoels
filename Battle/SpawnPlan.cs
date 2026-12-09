using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>
/// Where each player starts. The same function runs on every machine, so nothing about it is sent. Teams are spread along
/// the width of the battlefield (far apart), and the members of one team stand next to each other. Without teams every player is a team of one.
/// </summary>
internal static class SpawnPlan
{
    private const float MemberSpacing = 1.6f;
    private const float EdgeInset = 1.5f;

    internal static Vector2 For(RoomBattlefield field, RoomMatchSettings settings, IReadOnlyList<RoomPlayer> players, int playerId, Map2d map)
    {
        int TeamOf(RoomPlayer p) => settings.UsesFactions ? p.Faction : p.Id;
        var me = players.First(p => p.Id == playerId);
        var teams = players.Select(TeamOf).Distinct().OrderBy(t => t).ToList();
        int team = teams.IndexOf(TeamOf(me));
        var mates = players.Where(p => TeamOf(p) == TeamOf(me)).OrderBy(p => p.Id).ToList();
        int slot = mates.IndexOf(me);

        var b = field.Bounds;
        float along = teams.Count > 1 ? 0.12f + 0.76f * team / (teams.Count - 1) : 0.5f;
        float x = b.x + b.width * along + (slot - (mates.Count - 1) / 2f) * MemberSpacing;
        x = Mathf.Clamp(x, b.xMin + EdgeInset, b.xMax - EdgeInset);
        // The first floor below the top of the battlefield; a negative seek reports -1000 when there is none.
        float floor = map.getFootableY(x, (int)b.y, -Math.Max(1, (int)b.height));
        float y = floor > -999f ? floor - 1.2f : b.y + b.height * 0.5f;
        return new Vector2(x, y);
    }
}
