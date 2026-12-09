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

    /// <summary>The place to stand for a player, or null when the battlefield has no floor to stand on near the planned spot.</summary>
    internal static Vector2? For(RoomBattlefield field, RoomMatchSettings settings, IReadOnlyList<RoomPlayer> players, int playerId, Map2d map)
    {
        int TeamOf(RoomPlayer p) => settings.UsesFactions ? p.Faction : p.Id;
        var me = players.First(p => p.Id == playerId);
        var teams = players.Select(TeamOf).Distinct().OrderBy(t => t).ToList();
        int team = teams.IndexOf(TeamOf(me));
        var mates = players.Where(p => TeamOf(p) == TeamOf(me)).OrderBy(p => p.Id).ToList();
        int slot = mates.IndexOf(me);

        var b = field.Bounds;
        float along = teams.Count > 1 ? 0.12f + 0.76f * team / (teams.Count - 1) : 0.5f;
        float planned = b.x + b.width * along + (slot - (mates.Count - 1) / 2f) * MemberSpacing;
        float min = b.xMin + EdgeInset, max = b.xMax - EdgeInset;
        // The planned column may be a pit or a wall; the nearest column with a floor is used instead.
        for (int step = 0; step <= (int)b.width; step++)
        {
            foreach (int sign in step == 0 ? new[] { 0 } : new[] { 1, -1 })
            {
                float x = Mathf.Clamp(planned + sign * step, min, max);
                int floor = FloorRow(map, (int)x, b);
                if (floor >= 0) return new Vector2(x, floor - 1.2f);
            }
        }
        return null;
    }

    /// <summary>The first row inside the battlefield, from the top, that is solid ground with two open rows above it; -1 when there is none.</summary>
    private static int FloorRow(Map2d map, int column, Rect bounds)
    {
        for (int row = (int)Math.Ceiling(bounds.yMin) + 2; row < (int)bounds.yMax; row++)
        {
            if (CCON.canFootOn(map.getConfig(column, row)) && !CCON.canFootOn(map.getConfig(column, row - 1)) && !CCON.canFootOn(map.getConfig(column, row - 2)))
                return row;
        }
        return -1;
    }
}
