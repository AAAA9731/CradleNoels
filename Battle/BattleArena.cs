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

    internal BattleArena(Rect battlefield)
    {
        // The battlefield rectangle is where enemies are summoned; players need room above it to jump and a little below it.
        full = Rect.MinMaxRect(battlefield.xMin, battlefield.yMin - HeadroomAbove, battlefield.xMax, battlefield.yMax + RoomBelow);
        tight = full;
    }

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

    /// <summary>Shrinks the area to a box around the spawn point.</summary>
    internal void Enclose(Vector2 spawn)
    {
        tight = Rect.MinMaxRect(spawn.x - 1.25f, spawn.y - 4f, spawn.x + 1.25f, spawn.y + 2f);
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

    /// <summary>Call every frame: grows the area when expanding and pushes the player back inside.</summary>
    internal void Tick(PRNoel player, float deltaSeconds)
    {
        if (expanding) progress = Mathf.Min(1f, progress + deltaSeconds / ExpandSeconds);
        var area = Current;
        player.getPosition(out float x, out float y);
        float cx = Mathf.Clamp(x, area.xMin + Margin, area.xMax - Margin);
        float cy = Mathf.Clamp(y, area.yMin, area.yMax);
        if (Mathf.Approximately(cx, x) && Mathf.Approximately(cy, y)) return;
        player.setTo(cx, cy);
        player.Phy?.killSpeedForce(true, true, true, true, true);
    }
}
