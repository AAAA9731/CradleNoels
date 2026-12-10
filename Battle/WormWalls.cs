using System.Collections.Generic;
using m2d;
using nel;
using XX;
using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>
/// The game's worm walls grab the player and play an adult-only scene, which a match does not have. In a match the walls are taken
/// apart as their map loads (see the NelChipWormHead patches) and the space they filled becomes a plain contact hazard: touching it
/// costs health the way touching a spike does, with the same knock-back and the same grace time before the next hit.
/// </summary>
internal static class WormWalls
{
    private static readonly List<NelChipWormHead> Walls = new List<NelChipWormHead>();

    /// <summary>Takes the worm trap off a wall that has just been set up, and keeps the wall as a hazard.</summary>
    internal static void Replace(NelChipWormHead wall)
    {
        if (!MatchFlow.InMatchWorld || wall.mclms <= 0) return;
        if (wall.Worm != null)
        {
            wall.Worm.destruct();
            wall.Worm = null;
        }
        if (wall.GobCld != null)
        {
            IN.DestroyOne(wall.GobCld);
            wall.GobCld = null;
        }
        if (!Walls.Contains(wall)) Walls.Add(wall);
    }

    /// <summary>Forgets a wall whose map is closing.</summary>
    internal static void Forget(NelChipWormHead wall) => Walls.Remove(wall);

    // Worm heads form one rectangle across several chips, including cells outside the head tile.
    private static Rect Bounds(NelChipWormHead wall) =>
        Rect.MinMaxRect(wall.mcld_left, wall.mcld_top, wall.mcld_right, wall.mcld_bottom);

    internal static List<Rect> BoundsOn(Map2d map)
    {
        var result = new List<Rect>();
        foreach (var wall in Walls)
            if (wall.Mp == map && wall.mclms > 0) result.Add(Bounds(wall));
        return result;
    }

    /// <summary>Hurts the local player while it touches a wall. Called every frame by the match driver.</summary>
    internal static void Tick()
    {
        if (!MatchFlow.PlayerPlaced || Walls.Count == 0) return;
        var pr = ShadowNoels.LocalPlayer;
        if (pr == null || pr.destructed || !pr.is_alive) return;
        var m2d = M2DBase.Instance as NelM2DBase;
        if (m2d == null) return;
        foreach (var wall in Walls)
        {
            if (wall.Mp != pr.Mp) continue;
            var bounds = Bounds(wall);
            if (pr.mright <= bounds.xMin + 0.1f || pr.mleft >= bounds.xMax - 0.1f) continue;
            if (pr.mbottom <= bounds.yMin + 0.1f || pr.mtop >= bounds.yMax - 0.1f) continue;
            var hazard = m2d.MDMGCon.Create(MAPDMG.SPIKE, bounds.x, bounds.y, bounds.width, bounds.height);
            if (hazard == null) return;
            var attack = hazard.GetAtk(null, pr, out float efx, out float efy);
            if (attack != null) pr.applyDamageFromMap(hazard, attack, efx, efy);
            m2d.MDMGCon.Release(hazard);
            return;
        }
    }
}
