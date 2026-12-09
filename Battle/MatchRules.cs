using nel.gm;
using XX;

namespace CradleNoels.Battle;

/// <summary>What a running match changes about the game's own menus and pausing.</summary>
internal static class MatchRules
{
    /// <summary>True while the game menu is opening or closing; the game pauses its world in those calls.</summary>
    internal static bool MenuTransition { get; set; }

    /// <summary>Other players keep moving while one player reads a menu, so the menu must not pause the world.</summary>
    internal static bool KeepsWorldRunning => MatchFlow.InMatchWorld && MenuTransition;

    /// <summary>Menu pages that cannot be used in a match: the map, the story, the bench and saving/loading. Their buttons are disabled.</summary>
    internal static bool Removes(CATEG category) =>
        MatchFlow.InMatchWorld && (category == CATEG.MAP || category == CATEG.SCENARIO || category == CATEG.BENCH || category == CATEG.SVD_SELECT);

    /// <summary>
    /// Players can look at what they have (magic, skills, plugins) but not change it during a match. Returns true when the
    /// change must be refused, and tells the player so with the game's "locked" sound.
    /// </summary>
    internal static bool Refuses()
    {
        if (!MatchFlow.InMatchWorld) return false;
        SND.Ui.play("locked");
        return true;
    }
}
