using m2d;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The area the local player may move in. Before the fight it is a small box around the spawn; when the countdown ends it
/// grows to the whole battlefield. Other players are not restricted here: each machine confines its own player.
/// </summary>
internal sealed class BattleArena
{
    private const float ExpandSeconds = 1.2f;
    private const float Margin = 0.4f;
    private const float HeadroomAbove = 5f;
    private const float RoomBelow = 1f;
    private readonly Rect full;
    private Rect tight;
    private float progress;
    private bool expanding;
    private bool rebounding;

    internal BattleArena(Rect battlefield)
    {
        // The battlefield rectangle is where enemies are summoned; players need room above it to jump and a little below it.
        full = PlayableBounds(battlefield);
        tight = full;
    }

    internal static Rect PlayableBounds(Rect battlefield) => Rect.MinMaxRect(battlefield.xMin, battlefield.yMin - HeadroomAbove,
        battlefield.xMax, battlefield.yMax + RoomBelow);

    internal bool Expanded => expanding && progress >= 1f;

    private Map2d map;
    private M2DrawBinder binder;

    /// <summary>Draws the red wall of the area on the given map, the way the game draws the edge of a summoner's area. Safe to call every frame.</summary>
    internal void Bind(Map2d target)
    {
        if (map == target && binder != null) return;
        Unbind();
        map = target;
        binder = target.setED("CradleNoelsArena", Draw);
    }

    internal void Unbind()
    {
        try { if (map != null && binder != null) map.remED(binder); }
        catch (System.Exception ex) { Plugin.Logger.LogDebug("Removing the area wall: " + ex.Message); }
        map = null;
        binder = null;
        rebounding = false;
    }

    private static float Glow(float distance) => distance < 4f ? 0.25f + 0.75f * (1f - X.ZLINE(distance, 4f)) : 0f;

    private bool Draw(EffectItem Ef, M2DrawBinder Ed)
    {
        var player = ShadowNoels.LocalPlayer;
        if (map == null || player == null || player.destructed || !player.is_alive) return true;
        var area = Current;
        float glow = Mathf.Max(Mathf.Max(Glow(player.x - area.xMin), Glow(area.xMax - player.x)),
            Mathf.Max(Glow(player.y - area.yMin), Glow(area.yMax - player.y)));
        if (glow <= 0f) return true;
        Ef.x = area.center.x;
        Ef.y = area.center.y;
        float w = area.width * map.CLENB, h = area.height * map.CLENB, thickness = map.CLENB * 2f;
        MeshDrawer mesh = Ef.GetMesh("", MTR.MtrFireWall);
        mesh.Col = mesh.ColGrd.Set(4293140802u).mulA(glow).C;
        mesh.ColGrd.setA(0f);
        mesh.allocUv2(8);
        mesh.RectDoughnut(0f, 0f, w + thickness, h + thickness, 0f, 0f, w, h, false, 1f);
        mesh.Uv2(30f, 60f);
        mesh.allocUv2(0, true);
        return true;
    }

    /// <summary>All members of the same side receive the same preparation area.</summary>
    internal void Enclose(Rect area)
    {
        tight = area;
        progress = 0f;
        expanding = false;
    }

    internal void Expand() => expanding = true;

    internal Rect Current
    {
        get
        {
            float e = progress * progress * (3f - 2f * progress);
            return Rect.MinMaxRect(Mathf.Lerp(tight.xMin, full.xMin, e), Mathf.Lerp(tight.yMin, full.yMin, e),
                Mathf.Lerp(tight.xMax, full.xMax, e), Mathf.Lerp(tight.yMax, full.yMax, e));
        }
    }

    // The bottom edge is tiled in map coordinates. Resolve just the impacted tile, including a fall
    // that crossed the whole tile in one logic step. Corner hits use the nearest tile on the edge.
    internal static Rect? BottomSpike(Rect area, float x, float feet, bool grounded)
    {
        if (area.width <= 0 || feet < area.yMax || (grounded && feet <= area.yMax + .08f)) return null;
        int column = System.Math.Clamp((int)System.Math.Floor(x), (int)System.Math.Floor(area.xMin),
            (int)System.Math.Ceiling(area.xMax) - 1);
        return Rect.MinMaxRect(System.Math.Max(column, area.xMin), area.yMax,
            System.Math.Min(column + 1, area.xMax), area.yMax + 1f);
    }

    private void HitBottom(PRNoel player, Rect area, Rect tile, float x)
    {
        if (expanding && !MatchFlow.LocalDown && player.is_alive)
        {
            var damage = player.Mp.M2D.MDMGCon;
            var spike = damage.Create(MAPDMG.SPIKE, tile.x, tile.y, tile.width, tile.height);
            if (spike != null)
            {
                try
                {
                    var attack = spike.GetAtk(null, player, out float hitX, out float hitY);
                    if (attack != null) player.applyDamageFromMap(spike, attack, hitX, hitY);
                }
                finally { damage.Release(spike); }
            }
        }

        // Native spikes kick sideways. Give a vertical rebound even during damage immunity.
        // A second fall without a landing returns the player to the nearest standable tile.
        float y = area.yMax - player.sizey - .12f;
        bool landed = false;
        if (rebounding || player.hp <= 0)
        {
            var floors = SpawnPlan.SafeFloors(area, player.Mp, out _);
            var landing = NearestLanding(area, floors, x, player.sizey);
            if (landing.HasValue)
            {
                x = landing.Value.x;
                y = landing.Value.y;
                landed = true;
            }
        }
        rebounding = !landed;
        player.Phy?.killSpeedForce(true, true, true, true, true);
        player.setTo(x, y);
        if (!landed) player.Phy?.addFoc(FOCTYPE.JUMP | FOCTYPE._RELEASE, 0f, -.2f, -1f, 0, 6);
    }

    internal static Vector2? NearestLanding(Rect area, System.Collections.Generic.IReadOnlyList<Vector2> floors, float x, float halfHeight)
    {
        Vector2? best = null;
        float distance = float.MaxValue;
        foreach (var floor in floors)
        {
            float surface = floor.y + SpawnPlan.StandingOffset;
            float y = surface - halfHeight - .12f;
            if (surface > area.yMax + .001f || y < area.yMin || floor.x < area.xMin + Margin || floor.x > area.xMax - Margin) continue;
            float dx = floor.x - x, dy = surface - area.yMax;
            float d = dx * dx + dy * dy;
            if (d >= distance) continue;
            best = new Vector2(floor.x, y);
            distance = d;
        }
        return best;
    }

    /// <summary>Call every frame: grows the arena and resolves contacts against its four edges.</summary>
    internal void Tick(PRNoel player, float deltaSeconds)
    {
        if (expanding) progress = Mathf.Min(1f, progress + deltaSeconds / ExpandSeconds);
        var area = Current;
        player.getPosition(out float x, out float y);
        float cx = Mathf.Clamp(x, area.xMin + Margin, area.xMax - Margin);
        if (map == player.Mp && map != null && !MatchFlow.Spectating)
        {
            bool grounded = player.hasFoot();
            var tile = BottomSpike(area, cx, player.mbottom, grounded);
            if (tile.HasValue && !MatchFlow.LocalDown)
            {
                HitBottom(player, area, tile.Value, cx);
                return;
            }
            if (grounded) rebounding = false;
        }
        float cy = Mathf.Clamp(y, area.yMin, area.yMax);
        if (Mathf.Approximately(cx, x) && Mathf.Approximately(cy, y)) return;
        player.setTo(cx, cy);
        player.Phy?.killSpeedForce(true, true, true, true, true);
    }
}
