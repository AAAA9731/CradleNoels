using System;
using System.Collections.Generic;
using System.Linq;
using m2d;
using UnityEngine;

namespace CradleNoels.Battle;

internal static class SpawnPlan
{
    internal const float StandingOffset = 1.2f;

    internal readonly struct Placement
    {
        internal readonly Vector2 Position;
        internal readonly Rect Area;
        internal Placement(Vector2 position, Rect area) { Position = position; Area = area; }
    }

    internal static Placement? For(RoomBattlefield field, RoomMatchSettings settings, IReadOnlyList<RoomPlayer> players, int playerId, Map2d map, out int excluded)
    {
        var floors = SafeFloors(field.Bounds, map, out excluded);
        if (floors.Count == 0 && excluded > 0)
        {
            var expanded = BattleArena.PlayableBounds(field.Bounds);
            floors = SafeFloors(expanded, map, out _);
            // A landing must stay above the actual lower wall.
            floors.RemoveAll(pos => pos.y + StandingOffset > expanded.yMax);
        }
        var layout = Layout(field.Bounds, floors, players, settings);
        return layout.TryGetValue(playerId, out var placement) ? placement : (Placement?)null;
    }

    internal static List<Vector2> SafeFloors(Rect bounds, Map2d map, out int excluded)
    {
        var floors = Floors(bounds, map.clms, map.rows, map.getConfig);
        var worms = WormWalls.BoundsOn(map);
        excluded = worms.Count == 0 ? 0 : floors.RemoveAll(p => NearWorm(p, worms));
        return floors;
    }

    internal static bool NearWorm(Vector2 position, IReadOnlyList<Rect> worms)
    {
        // Check from above Noel's standing head to below the supporting tile. The extra
        // tile also covers settling on a slope and small movements at the spawn.
        float surface = position.y + StandingOffset;
        var clearance = Rect.MinMaxRect(position.x - 1.25f, surface - 3f,
            position.x + 1.25f, surface + 1.25f);
        foreach (var wall in worms)
            if (wall.Overlaps(clearance)) return true;
        return false;
    }

    internal static List<Vector2> Floors(Rect bounds, int columns, int rows, Func<int, int, int> config)
    {
        var floors = new List<Vector2>();
        int left = Math.Max(0, (int)Math.Ceiling(bounds.xMin));
        int right = Math.Min(columns, (int)Math.Floor(bounds.xMax));
        int top = Math.Max(2, (int)Math.Ceiling(bounds.yMin + StandingOffset));
        int bottom = Math.Min(rows - 1, (int)Math.Floor(bounds.yMax + 1));
        for (int x = left; x < right; x++)
            for (int y = top; y <= bottom; y++)
            {
                int foot = config(x, y);
                if (!CCON.canFootOn(foot) || CCON.isDangerous(foot)) continue;
                int body = config(x, y - 1), head = config(x, y - 2);
                if (!CCON.canFootOn(body) && !CCON.isDangerous(body) && !CCON.canFootOn(head) && !CCON.isDangerous(head))
                    floors.Add(new Vector2(x + .5f, y - StandingOffset));
            }
        return floors;
    }

    internal static Dictionary<int, Placement> Layout(Rect bounds, IReadOnlyList<Vector2> floors, IReadOnlyList<RoomPlayer> players, RoomMatchSettings settings)
    {
        // Floors are in map-column/row order. Player IDs break roster ordering ties on every peer.
        var layout = new Dictionary<int, Placement>();
        var groups = players.GroupBy(p => settings.HasPlayerCombat ? p.Faction : 0).OrderBy(g => g.Key).ToArray();
        if (floors.Count == 0 || groups.Length == 0) return layout;
        var anchors = Anchors(floors, groups.Length, bounds.center);
        for (int group = 0; group < groups.Length; group++)
        {
            Vector2 anchor = anchors[group];
            var members = groups[group].OrderBy(p => p.Id).ToArray();
            // Keep teammates on the same landing when possible. Reserve cells closer to another side for that side.
            var nearby = floors.Where(p => Math.Abs(p.y - anchor.y) <= 1.1f && Math.Abs(p.x - anchor.x) <= 4f
                    && anchors.All(a => (p - anchor).sqrMagnitude <= (p - a).sqrMagnitude))
                .OrderBy(p => (p - anchor).sqrMagnitude).Take(members.Length).ToArray();
            float padding = members.Length > 1 ? 2.5f : 1.5f;
            float width = Math.Min(bounds.width, nearby.Max(p => p.x) - nearby.Min(p => p.x) + 2 * padding);
            float x = Math.Clamp(nearby.Min(p => p.x) - padding, bounds.xMin, Math.Max(bounds.xMin, bounds.xMax - width));
            var area = Rect.MinMaxRect(x, Math.Max(bounds.yMin - 5, nearby.Min(p => p.y) - 4),
                x + width, Math.Min(bounds.yMax + 1, nearby.Max(p => p.y) + 2));
            for (int i = 0; i < members.Length; i++)
                layout.Add(members[i].Id, new Placement(nearby[i % nearby.Length], area));
        }
        return layout;
    }

    private static List<Vector2> Anchors(IReadOnlyList<Vector2> floors, int count, Vector2 center)
    {
        if (count == 1) return new List<Vector2> { floors.OrderBy(p => (p - center).sqrMagnitude).First() };
        Vector2 first = floors[0], second = first;
        float farthest = -1;
        for (int i = 0; i < floors.Count; i++)
            for (int j = i + 1; j < floors.Count; j++)
            {
                float distance = (floors[i] - floors[j]).sqrMagnitude;
                if (distance <= farthest) continue;
                first = floors[i]; second = floors[j]; farthest = distance;
            }
        var anchors = new List<Vector2> { first, second };
        while (anchors.Count < count)
        {
            Vector2 next = floors.OrderByDescending(p => anchors.Min(a => (p - a).sqrMagnitude)).First();
            anchors.Add(next);
        }
        return anchors;
    }
}
