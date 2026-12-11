using System.Collections.Generic;
using CradleLoader;
using CradleLoader.UI;
using CradleNoels.Room.Lobby;
using nel;
using nel.mgm.smncr;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The simulator's room panel, a state of the garage's creator. The host confirms a file, places spawns and starts;
/// guests sync the file, get ready and wait. Patches call into this class; it does nothing outside a simulation match.
/// </summary>
internal static class SimBattlePanel
{
    private static UiSmnCreator.STATE? panelState;
    private static CUIRuntime lobby;
    private static SimLobbyViewModel lobbyModel;
    private static SimBattle.SpawnTarget placeTarget;
    private static SimPoint? placed;

    internal static UiSmnCreator Owner { get; private set; }
    internal static UiSmnCreator.STATE State
    {
        get
        {
            panelState ??= CLAPI.Enums.For<UiSmnCreator.STATE>().Add("aaaa.cradlenoels.sim_panel").Value;
            return panelState.Value;
        }
    }
    internal static bool Placing { get; private set; }
    /// <summary>The lobby window or its room settings page is on screen.</summary>
    internal static bool LobbyShown => SimBattle.Active && (SimRules.IsOpen || lobby?.State == CUIState.Shown);
    internal static bool ReturnPending { get; set; }
    private static bool mapInputOff, entering, dialogWasOpen;
    private static CradleLoader.UI.CuiDialogHandle dialog;
    // The frame the cancel key asked for the confirm dialog, or -1.
    private static int askFrame = -1;
    private static readonly HashSet<aBtn> hiddenRows = new();
    private const string StartKey = "_smnc_generate_pr";
    private const string CoverKey = "CRADLENOELS_SIMLOBBY";
    private static bool covering;
    /// <summary>The chat of the lobby window.</summary>
    internal static readonly ChatColumn Chat = new(() => lobby?.State == CUIState.Shown && !SimRules.IsOpen && dialog?.IsOpen != true, enterOpens: false);

    /// <summary>Every frame: the lobby and its settings page are not to be covered by the player's picture.</summary>
    internal static void Tick()
    {
        bool shown = LobbyShown;
        if (shown == covering) return;
        covering = shown;
        if (shown) HudCover.Hide(CoverKey);
        else HudCover.Restore(CoverKey);
    }

    private static RoomSession Session => SimBattle.Session;

    internal static bool Owns(UiSmnCreator creator) => creator != null && creator == Owner;

    internal static void Create(UiSmnCreator creator)
    {
        if (Owner == creator) return;
        Owner = creator;
        SimBattle.Creator = creator;
        Placing = ReturnPending = mapInputOff = dialogWasOpen = false;
        askFrame = -1;
        entering = true;
        placed = null;
        hiddenRows.Clear();
    }

    /// <summary>The match is over: the window belongs to a creator that is going away.</summary>
    internal static void Close()
    {
        SimRules.Close(restorePanel: false);
        Chat.Suspend();
        // Destroyed without hiding first: at world end its boxes can be gone, and the creator goes away with them.
        TitleFlow.Discard(lobby);
        lobby = null;
        lobbyModel = null;
        Owner = null;
        SimBattle.Creator = null;
        Placing = ReturnPending = mapInputOff = entering = false;
        placed = null;
        // A confirm dialog outlives the world, and its button would act on whichever match came next.
        // Closing gives the focus back to a window that may be gone, and the match's teardown must still finish.
        try { dialog?.Close(); }
        catch (System.Exception ex) { Plugin.Logger.LogDebug("Closing the dialog: " + ex.Message); }
        dialog = null;
        hiddenRows.Clear();
    }

    /// <summary>Host: the confirmed file opens the panel.</summary>
    internal static void Enter()
    {
        if (Owner != null) Owner.changeState(State);
    }

    /// <summary>Shows the lobby window, rebuilt from the room session.</summary>
    internal static void Show()
    {
        if (Owner == null || Session == null) return;
        Owner.BxFile?.deactivate();
        SetMapInput(false);
        lobbyModel ??= new SimLobbyViewModel();
        lobbyModel.Refresh();
        // A window shown again would keep its old texts (a spawn just placed, for one), so it is rebuilt first.
        if (lobby == null) lobby = new CUIRuntime(new SIMLOBBY { ViewModel = lobbyModel });
        else
        {
            Chat.Suspend(resume: true);
            lobby.Rebuild();
        }
        lobby.Show();
        lobby.Focus();
    }

    internal static void Hide()
    {
        SimRules.Close(restorePanel: false);
        Conceal();
        SetMapInput(true);
    }

    // The stage editor's full-screen map button lies in front of CUI windows and its crosshair cursor stays on,
    // so both are off while the lobby is shown.
    private static void SetMapInput(bool enabled)
    {
        if (Owner == null || mapInputOff != enabled) return;
        mapInputOff = !enabled;
        var area = Owner.SED?.WholeArea;
        if (area != null) area.gameObject.SetActive(enabled);
        if (!enabled) CURS.Rem("NORMAL", "tl_cross");
        else if (Owner.state != UiSmnCreator.STATE.OFFLINE) CURS.Set("NORMAL", "tl_cross");
    }

    /// <summary>Hides the lobby window, leaving the room settings page as it is.</summary>
    internal static void Conceal()
    {
        Chat.Suspend();
        lobby?.Hide();
    }

    /// <summary>Rebuilds the lobby window from the room session, when it is the one on screen.</summary>
    internal static void Redraw()
    {
        if (Owner == null || lobby == null || Owner.state != State || lobby.State != CUIState.Shown) return;
        lobbyModel.Refresh();
        Chat.Suspend(resume: true);
        lobby.Rebuild();
    }

    /// <summary>The creator's run loop, before the game runs its own state: applies a queued start and handles the panel's keys.</summary>
    internal static void Run(UiSmnCreator creator)
    {
        if (!SimBattle.Active || !Owns(creator)) return;
        SimBattle.Pump();
        if (SimRules.IsOpen)
        {
            SimRules.Tick();
            return;
        }
        if (ReturnPending)
        {
            ReturnPending = false;
            if (creator.state == UiSmnCreator.STATE.FILESEL) SimBattle.SelectConfirmed(creator);
            if (creator.state is UiSmnCreator.STATE.SCREATE or UiSmnCreator.STATE.FILESEL) creator.changeState(State);
        }
        // The lobby, not the game's file list, is the first screen of the match.
        if (entering && creator.state != UiSmnCreator.STATE.OFFLINE && creator.state != UiSmnCreator.STATE.PREPARE)
        {
            entering = false;
            SimBattle.SelectConfirmed(creator);
            SimBattle.Republish();
            creator.changeState(State);
        }
        // Guests never edit: whatever screen the creator opens for them is replaced by the lobby.
        if (!SimBattle.IsHost && creator.state != State && creator.state != UiSmnCreator.STATE.OFFLINE &&
            creator.state != UiSmnCreator.STATE.PREPARE)
            creator.changeState(State);
        // The key that closes a dialog must not open the next one.
        bool dialogOpen = dialog?.IsOpen == true;
        if (askFrame >= 0 && UnityEngine.Time.frameCount > askFrame)
        {
            // A frame later: a dialog opened on the press itself reads the same press and closes at once.
            askFrame = -1;
            if (creator.state == State && !dialogOpen)
            {
                if (SimBattle.IsHost) AskReturnToRoom();
                else AskLeave();
            }
        }
        else if (askFrame < 0 && creator.state == State && !dialogOpen && !dialogWasOpen && !ChatOverlay.BlocksInput && TitleFlow.CancelPressed())
        {
            SND.Ui.play("cancel");
            askFrame = UnityEngine.Time.frameCount;
        }
        dialogWasOpen = dialogOpen;
    }

    /// <summary>Placing a spawn: the editor's move of the start object (or of a point) reports the chosen point here.</summary>
    internal static void Captured(int x, int y) => placed = new SimPoint { X = (short)x, Y = (short)y };

    /// <summary>The editor leaves the move: the chosen point (if any) becomes the target's, and the panel comes back next frame.</summary>
    internal static void Finish()
    {
        Placing = false;
        if (placed.HasValue) SimBattle.SetPoint(placeTarget, placed.Value);
        placed = null;
        ReturnPending = true;
    }

    /// <summary>A placement is abandoned (the creator left the editor some other way): nothing changes.</summary>
    internal static void CancelPlacing()
    {
        Placing = false;
        placed = null;
        ReturnPending = false;
    }

    /// <summary>Host: the game's file list and editor. The published map stays until another one is confirmed.</summary>
    internal static void EditMap() => Owner?.changeState(UiSmnCreator.STATE.FILESEL);

    /// <summary>The editor's own row for the start point is hidden: spawns are placed from the lobby.</summary>
    internal static void HideStartRow(SmncStageEditor editor)
    {
        editor.FD_MakeStgoRowAfter += (_, button) =>
        {
            bool start = int.TryParse(button.title, out int row) && row >= 0 && row < editor.CurFile.Astgo.Count &&
                editor.CurFile.Astgo[row].key == StartKey;
            if (start)
            {
                hiddenRows.Add(button);
                button.SetLocked(true);
                button.gameObject.SetActive(false);
            }
            // Rows are pooled, so a hidden button can come back as another row.
            else if (hiddenRows.Remove(button))
            {
                button.SetLocked(false);
                button.gameObject.SetActive(true);
            }
            return true;
        };
    }

    /// <summary>Starts the editor's move of the start object for one spawn. The file itself is not changed by the move.</summary>
    internal static void Place(SimBattle.SpawnTarget target)
    {
        var creator = Owner;
        if (creator == null) return;
        Conceal();
        var file = creator.CurFile;
        int row = -1;
        file?.FindStgo(StartKey, out row);
        if (file == null || row < 0)
        {
            SND.Ui.play("locked");
            Show();
            return;
        }
        placeTarget = target;
        Placing = true;
        placed = null;
        creator.changeState(UiSmnCreator.STATE.SCREATE);
        var sed = creator.SED;
        sed.fnChangedListStgo(sed.BConL, sed.BConL.selected, row);
        if (sed.state != SmncStageEditor.STATE.MOVE)
        {
            CancelPlacing();
            creator.changeState(State);
            return;
        }
        var start = SimBattle.CurrentPoint(target);
        var stgo = sed.StgoMaking;
        stgo.x = start.X;
        stgo.y = start.Y;
        sed.StgoMaking = stgo;
        sed.inputStgoMakingPosition(stgo.x, stgo.y);
        sed.drawCheck();
    }

    /// <summary>Guest: leaving the lobby asks first, then leaves the match.</summary>
    internal static void AskLeave()
    {
        dialog = CradleLoader.UI.CuiDialog.Confirm(Localization.CradleNoelsText.cradlenoels_sim_leaveconfirm, () => MatchFlow.Leave());
    }

    /// <summary>Host: leaving the lobby ends the simulation for the whole room, after a confirm.</summary>
    internal static void AskReturnToRoom()
    {
        dialog = CradleLoader.UI.CuiDialog.Confirm(Localization.CradleNoelsText.cradlenoels_sim_toroomconfirm, () => Session?.EndSimulation());
    }
}
