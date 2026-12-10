using System;
using CradleLoader;
using CradleLoader.UI;
using CradleNoels.Room;
using CradleNoels.Room.Lobby;
using CradleNoels.Title;
using nel;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The room settings page of the simulation lobby. The host edits the room's rules, guests read them.
/// The page covers the simulator panel, which is hidden while it is open; its editors open on top of it.
/// </summary>
internal static class SimRules
{
    private static SIMRULES page;
    private static CUIRuntime pageRuntime, editorRuntime;
    private static UiBoxDesigner pageWindow;
    private static aBtn pageSelection;
    private static float pageAlpha;

    internal static bool IsOpen => pageRuntime != null;

    /// <summary>Opens the page for the current room. Does nothing outside a simulation match.</summary>
    internal static void Open()
    {
        var room = SimBattle.Session?.Room;
        if (pageRuntime != null || room == null) return;
        page = new SIMRULES { ViewModel = room };
        pageRuntime = new CUIRuntime(page);
        pageRuntime.Show();
        pageRuntime.Focus();
        pageWindow = page.Root.GetComponentInParent<UiBoxDesigner>();
        TitleFlow.EditorHost = pageWindow;
        SimBattlePanel.Conceal();
    }

    /// <summary>Runs from the panel's frame while the page is open: opens the editor the page asks for, and handles back and cancel.</summary>
    internal static void Tick()
    {
        if (pageRuntime == null || ChatOverlay.BlocksInput) return;
        var room = SimBattle.Session?.Room;
        if (editorRuntime == null && room != null && TitleFlow.TryTakeEditorRequest(room, out var editor))
        {
            OpenEditor(editor);
            return;
        }
        bool back = TitleFlow.TryTakeReturnRequest();
        if (!back && !TitleFlow.CancelPressed()) return;
        if (!back) SND.Ui.play("cancel");
        if (editorRuntime != null) CloseEditor();
        else Close(restorePanel: true);
    }

    /// <summary>Closes the page and its editor. The panel comes back unless the match is ending or a battle is starting.</summary>
    internal static void Close(bool restorePanel)
    {
        if (pageRuntime == null) return;
        if (editorRuntime != null)
        {
            TitleFlow.DestroyEditor(editorRuntime);
            editorRuntime = null;
        }
        TitleFlow.ClearRoomRequests();
        TitleFlow.EditorHost = null;
        LabeledInputField.CurFocused?.Blur();
        TitleFlow.Discard(pageRuntime);
        pageRuntime = null;
        page = null;
        pageWindow = null;
        pageSelection = null;
        if (restorePanel) SimBattlePanel.Show();
    }

    private static void OpenEditor(ICUI editor)
    {
        LabeledInputField.CurFocused?.Blur();
        pageSelection = aBtn.PreSelected;
        pageAlpha = pageWindow.alpha;
        pageWindow.Focusable(true, _click_focusflag: false);
        pageWindow.hide();
        pageWindow.setAlpha(pageAlpha * 0.55f);
        var runtime = new CUIRuntime(editor);
        try
        {
            runtime.Show();
            runtime.Focus();
            editorRuntime = runtime;
        }
        catch (Exception ex)
        {
            CLAPI.Errors.Report(ex, "Opening the room editor");
            TitleFlow.DestroyEditor(runtime);
            RestorePage();
        }
    }

    private static void CloseEditor()
    {
        TitleFlow.DestroyEditor(editorRuntime);
        editorRuntime = null;
        RestorePage();
    }

    private static void RestorePage()
    {
        pageWindow.bind();
        pageWindow.setAlpha(pageAlpha);
        pageRuntime.Focus();
        if (pageSelection != null && pageSelection.isActive()) pageSelection.Select();
        pageSelection = null;
    }
}
