using System.Collections.Generic;
using m2d;
using nel;
using XX;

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

    /// <summary>Hurts the local player while it touches a wall. Called every frame by the match driver.</summary>
    internal static void Tick()
    {
        if (Walls.Count == 0) return;
        var pr = ShadowNoels.LocalPlayer;
        if (pr == null || pr.destructed || !pr.is_alive) return;
        var m2d = M2DBase.Instance as NelM2DBase;
        if (m2d == null) return;
        foreach (var wall in Walls)
        {
            if (wall.Mp != pr.Mp) continue;
            if (pr.mright <= wall.mcld_left + 0.1f || pr.mleft >= wall.mcld_right - 0.1f) continue;
            if (pr.mbottom <= wall.mcld_top + 0.1f || pr.mtop >= wall.mcld_bottom - 0.1f) continue;
            var hazard = m2d.MDMGCon.Create(MAPDMG.SPIKE, wall.mcld_left, wall.mcld_top, wall.mcld_right - wall.mcld_left, wall.mcld_bottom - wall.mcld_top);
            if (hazard == null) return;
            var attack = hazard.GetAtk(null, pr, out float efx, out float efy);
            if (attack != null) pr.applyDamageFromMap(hazard, attack, efx, efy);
            m2d.MDMGCon.Release(hazard);
            return;
        }
    }
}
