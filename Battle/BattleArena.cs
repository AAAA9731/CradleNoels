using m2d;
using nel;
using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>
/// The area the local player may move in. Before the fight it is a small box around the spawn; when the countdown ends it
/// grows to the whole battlefield. Other players are not restricted here: each machine confines its own player.
/// </summary>
internal sealed class BattleArena
{
    private const float ExpandSeconds = 1.2f;
    private const float Margin = 0.4f;
    private readonly Rect full;
    private Rect tight;
    private float progress;
    private bool expanding;

    internal BattleArena(Rect battlefield)
    {
        full = battlefield;
        tight = battlefield;
    }

    internal bool Expanded => expanding && progress >= 1f;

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
        float cy = Mathf.Clamp(y, area.yMin + Margin, area.yMax - Margin);
        if (Mathf.Approximately(cx, x) && Mathf.Approximately(cy, y)) return;
        player.setTo(cx, cy);
        player.Phy?.killSpeedForce(true, true, true, true, true);
    }
}
