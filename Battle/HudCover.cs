using nel;

namespace CradleNoels.Battle;

/// <summary>Keeps the player's picture and status bars from lying over a window of the mod.</summary>
internal static class HudCover
{
    // Lays out the left side again (0x8000), also on a frame the game would not draw (0x10000).
    private const uint RedrawLeftSide = 0x18000u;

    internal static void Hide(string key)
    {
        UIBase.FlgUiPictHide?.Add(key);
        UIStatus.FlgStatusHide.Add(key);
        var ui = UIBase.Instance;
        if (ui == null) return;
        // The game's switch only moves the figure; the framed panel behind it moves when the left side is laid out again.
        ui.redraw_flag_ |= RedrawLeftSide;
    }

    internal static void Restore(string key)
    {
        UIBase.FlgUiPictHide?.Rem(key);
        UIStatus.FlgStatusHide.Rem(key);
        var ui = UIBase.Instance;
        if (ui == null) return;
        ui.redraw_flag_ |= RedrawLeftSide;
    }
}
