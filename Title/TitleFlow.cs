using CradleLoader;
using CradleLoader.Res;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Client;
using CradleNoels.Localization;
using nel.title;
using XX;

namespace CradleNoels.Title
{
    /// <summary>Runs the multiplayer pages as states of the title scene.</summary>
    internal static class TitleFlow
    {
        private enum RoomEditor
        {
            None,
            PlayerProfile,
            Route,
            Map,
            Loadout,
            Weather,
            Enemies,
            Plugins,
            Skills,
            Magic,
            PlayerState
        }

        internal const string ButtonName = "&&cradlenoels_btn_multiplayer";
        private const string RoomCursor = "CRADLENOELS_ROOM";

        internal static HOSTCONFIG HostConfig { get; private set; }
        internal static ROOMPANEL RoomPanel { get; private set; }

        private static JOINROOM joinRoom;
        private static RoomSession session, returning;
        internal static void QueueReturn(RoomSession room, bool restoreBackground)
        {
            returning = room;
            previousRunInBackground = restoreBackground;
        }
        private static bool previousRunInBackground;
        private static SceneTitleTemp.STATE joinState;
        private static SceneTitleTemp.STATE hostConfigState;
        private static SceneTitleTemp.STATE roomState;
        private static SceneTitleTemp.STATE roomEditorState;
        private static SceneTitleTemp pageTitle;
        private static CUIRuntime pageRuntime;
        private static CUIRuntime editorRuntime;
        internal static nel.UiBox EditorBox { get; private set; }
        // The page that hosts the editors when it is not the title's lobby (the simulation lobby's settings page).
        internal static nel.UiBoxDesigner EditorHost { get; set; }
        private static float roomAlpha;
        private static bool roomDimmed;
        private static RoomRouteViewModel route;
        private static RoomEditor activeEditor;
        private static bool appendRound;
        private static aBtn roomSelection;

        private static bool selectorRequested;
        private static bool backRequested;
        private static bool roomExitRequested;
        private static HostRoomSettings roomRequested;
        private static MultiplayerMode lastMode;

        private static ICUI roomEditor;
        private static RoomEditor roomEditorRequested;
        private static bool roomReturnRequested;

        internal static void Register()
        {
            var states = CLAPI.Enums.For<SceneTitleTemp.STATE>();
            hostConfigState = states.Add("aaaa.cradlenoels.host_config").Value;
            joinState = states.Add("aaaa.cradlenoels.join").Value;
            joinRoom = new JOINROOM();
            joinRoom.ViewModel.JoinRequested += Join;
            roomState = states.Add("aaaa.cradlenoels.room").Value;
            roomEditorState = states.Add("aaaa.cradlenoels.room_editor").Value;

            HostConfig = new HOSTCONFIG();
            HostConfig.ViewModel.RoomCreated += settings => roomRequested = settings;
            RoomPanel = new ROOMPANEL();
            CLAPI.MainMenu.AddButton(ButtonName, OpenSelector, 2);
        }

        internal static void LoadPicture()
        {
            ModResources res = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault();
            MultiplayerModeSelector.Picture = res.Own.Image("title/multiplayer");
        }

        internal static void OpenSelector()
        {
            SceneTitleTemp title = UnityEngine.Object.FindObjectOfType<SceneTitleTemp>();
            if (title != null)
            {
                ShowSelector(title);
            }
        }

        private static void ShowSelector(SceneTitleTemp title)
        {
            selectorRequested = true;
            title.changeState(SceneTitleTemp.STATE.DIFF_SELECT);
        }

        internal static void BackFromHostConfig() => backRequested = true;

        internal static void RequestRoomExit() => roomExitRequested = true;

        internal static void RequestRoomReturn() => roomReturnRequested = true;

        internal static void RequestPlayerProfile() => roomEditorRequested = RoomEditor.PlayerProfile;

        internal static void RequestRoute() => roomEditorRequested = RoomEditor.Route;

        internal static void RequestRoundMap(bool append)
        {
            appendRound = append;
            roomEditorRequested = RoomEditor.Map;
        }

        internal static void RequestLoadout() => roomEditorRequested = RoomEditor.Loadout;
        internal static void RequestPlugins() => roomEditorRequested = RoomEditor.Plugins;
        internal static void RequestSkills() => roomEditorRequested = RoomEditor.Skills;
        internal static void RequestMagic() => roomEditorRequested = RoomEditor.Magic;
        internal static void RequestPlayerState() => roomEditorRequested = RoomEditor.PlayerState;

        internal static void RequestEnemies() => roomEditorRequested = RoomEditor.Enemies;
        internal static void RequestWeather() => roomEditorRequested = RoomEditor.Weather;
        /// <summary>The chat of the room page; Enter stays the confirm key there.</summary>
        internal static readonly ChatColumn RoomChat = new(() => pageTitle != null && pageTitle.state == roomState, enterOpens: false);
        internal static RoomSession CurrentRoom => session;

        internal static void AfterStateChanged(SceneTitleTemp title)
        {
            if (title == pageTitle && title.state != roomState && title.state != roomEditorState && title.state != joinState)
                StopSession();
            if (title == pageTitle)
            {
                if (pageRuntime.Handler == RoomPanel && title.state == roomEditorState && roomEditor != null)
                {
                    if (editorRuntime != null) return;
                    LabeledInputField.CurFocused?.Blur();
                    var window = RoomPanel.Root.GetComponentInParent<nel.UiBoxDesigner>();
                    roomSelection = aBtn.PreSelected;
                    roomAlpha = window.alpha;
                    window.Focusable(true, _click_focusflag: false);
                    window.hide();
                    window.setAlpha(roomAlpha * 0.55f);
                    roomDimmed = true;
                    ShowEditor(title);
                    return;
                }
                if (roomDimmed && title.state == roomState)
                {
                    CloseEditor();
                    var window = RoomPanel.Root.GetComponentInParent<nel.UiBoxDesigner>();
                    roomDimmed = false;
                    activeEditor = RoomEditor.None;
                    route = null;
                    window.bind();
                    window.setAlpha(roomAlpha);
                    pageRuntime.Focus();
                    if (roomSelection != null && roomSelection.isActive()) roomSelection.Select();
                    roomSelection = null;
                    return;
                }
                ClosePage();
            }

            ICUI page = title.state switch
            {
                var state when state == hostConfigState => HostConfig,
                var state when state == joinState => joinRoom,
                var state when state == roomState => RoomPanel,
                _ => null
            };
            if (page != null)
            {
                title.BxDiff?.destruct(true);
                title.BxDiff = null;
                title.TxOnePoint.text_content = "";
                OpenPage(title, page);
                return;
            }

            if (selectorRequested && title.state == SceneTitleTemp.STATE.DIFF_SELECT)
            {
                selectorRequested = false;
                title.BxDiff?.destruct(true);
                title.BxDiff = new MultiplayerModeSelector(title, lastMode);
            }
        }

        // The room window outlives its page for the time of its closing animation.
        private const float ClosingSeconds = 0.5f;
        private static CUIRuntime closingPage;
        private static float closingUntil;

        /// <summary>Every frame, in the title and in the game a started room leads to.</summary>
        internal static void TickClosingPage()
        {
            if (closingPage != null && UnityEngine.Time.unscaledTime >= closingUntil) FinishClosing();
        }

        private static void FinishClosing()
        {
            if (closingPage == null) return;
            Discard(closingPage);
            closingPage = null;
        }

        private static void OpenPage(SceneTitleTemp title, ICUI page)
        {
            // A window has one runtime at a time, so one still closing has to go before it is opened again.
            FinishClosing();
            pageTitle = title;
            pageRuntime = new CUIRuntime(page);
            pageRuntime.Show();
            pageRuntime.Focus();

            if (page == RoomPanel)
            {
                // Keep a pointer over non-interactive parts of the lobby and its editors.
                CURS.getCC(RoomCursor, no_make: false).priority = -1;
                CURS.Set(RoomCursor, "select");
            }
        }

        internal static nel.UiBoxDesigner PrepareEditorWindow(nel.UiBoxDesigner editor)
        {
            // The lobby uses 70, its player scroll uses 71. Native icon materials also use
            // LessEqual, so both editor refs (68 and 69) must be below both lobby refs.
            var host = EditorHost;
            if (host == null && RoomPanel.Root != null) host = RoomPanel.Root.GetComponentInParent<nel.UiBoxDesigner>();
            if (host != null) editor.box_stencil_ref_mask = host.box_stencil_ref_mask - 2;
            // Canvas rows, scrollbar meshes and text extend forward from their window.
            // Move the designer itself: CUIRuntime repositions its parent whenever focus changes.
            IN.setZ(editor.transform, -0.12f);
            EditorBox = editor.getBox();
            return editor;
        }

        internal static void RestoreRoomDimming(nel.UiBoxDesigner window)
        {
            if (!roomDimmed) return;
            window.hide();
            window.setAlpha(roomAlpha * 0.55f);
        }

        private static void ShowEditor(SceneTitleTemp title)
        {
            try
            {
                editorRuntime = new CUIRuntime(roomEditor);
                editorRuntime.Show();
                editorRuntime.Focus();
            }
            catch (System.Exception ex)
            {
                CLAPI.Errors.Report(ex, "Opening the room editor");
                title.changeState(roomState);
            }
        }

        private static void CloseEditor()
        {
            if (editorRuntime == null) return;
            DestroyEditor(editorRuntime);
            editorRuntime = null;
            roomEditor = null;
        }

        /// <summary>Destroys an editor opened from a room page (the title's lobby or the simulation lobby's settings page).</summary>
        internal static void DestroyEditor(CUIRuntime runtime)
        {
            LabeledInputField.CurFocused?.Blur();
            Discard(runtime);
            EditorBox = null;
        }

        /// <summary>Destroys a window that may live in a world that is going away.</summary>
        internal static void Discard(CUIRuntime window)
        {
            // When the world ends or the game quits, Unity may have destroyed parts of the window already.
            try { window?.Destroy(); }
            catch (System.NullReferenceException) { Plugin.Logger.LogDebug("A window was already gone when it was closed."); }
        }

        private static void ClosePage()
        {
            CloseEditor();
            roomDimmed = false;
            route = null;
            activeEditor = RoomEditor.None;
            roomEditorRequested = RoomEditor.None;
            roomReturnRequested = false;
            roomSelection = null;
            LabeledInputField.CurFocused?.Blur();
            CURS.Rem(RoomCursor);
            pageRuntime.Hide();
            if (pageRuntime.Handler == RoomPanel)
            {
                FinishClosing();
                closingPage = pageRuntime;
                closingUntil = UnityEngine.Time.unscaledTime + ClosingSeconds;
            }
            else pageRuntime.Destroy();
            pageRuntime = null;
            pageTitle = null;
        }

        private static void Attach(RoomSession next)
        {
            session = next;
            previousRunInBackground = UnityEngine.Application.runInBackground;
            UnityEngine.Application.runInBackground = true;
            session.RulesUpdated += RefreshGuestViews;
        }

        // The room is started: hand the session to the match (which keeps it alive in the game) and start a new game straight
        // in the battle map, skipping the opening.
        private static void LaunchMatch(SceneTitleTemp title)
        {
            var started = session;
            session = null;
            started.RulesUpdated -= RefreshGuestViews;
            MatchFlow.Begin(started, previousRunInBackground);
            if (MatchFlow.Active && !CLAPI.Errors.Guard(
                () => CLAPI.Game.World.TryStartTemporary(MatchFlow.Field?.MapKey), false, "starting a multiplayer world"))
            {
                MatchFlow.LaunchFailed();
            }
            if (!MatchFlow.Active && title.state != SceneTitleTemp.STATE.TOP) title.changeState(SceneTitleTemp.STATE.TOP);
            if (pageRuntime != null) ClosePage();
        }

        internal static void StopSession()
        {
            if (session == null) return;
            session.RulesUpdated -= RefreshGuestViews;
            session.Dispose();
            session = null;
            UnityEngine.Application.runInBackground = previousRunInBackground;
        }

        private static void Join(string address, int port, string password)
        {
            if (session != null) return;
            try
            {
                Attach(RoomSession.Join(address, port, password));
                joinRoom.ViewModel.SetStatus(true, CradleNoelsText.cradlenoels_client_connecting);
            }
            catch (System.Exception ex)
            {
                StopSession();
                Plugin.Logger.LogDebug("Connecting to room: " + ex.Message);
                joinRoom.ViewModel.SetStatus(false, CradleNoelsText.cradlenoels_client_lost);
            }
        }

        private static void RefreshGuestViews()
        {
            if (route == null) return;
            route.ReceiveSettings();
            if (activeEditor == RoomEditor.Weather && roomEditor is ROOMCONTENTS weather)
            {
                if (route.Slot == null) roomEditorRequested = RoomEditor.Route;
                else weather.ViewModel.Entries = route.Slot.Encounter.Weather;
                return;
            }
            if (activeEditor != RoomEditor.Enemies || roomEditor is not ROOMCONTENTS contents) return;
            if (!route.EnemiesCommand.CanExecute(null)) roomEditorRequested = RoomEditor.Route;
            else contents.ViewModel.Entries = route.Slot.Encounter.Enemies;
        }

        private static string DisconnectText(RoomEnd reason) => reason switch
        {
            RoomEnd.Kicked => CradleNoelsText.cradlenoels_client_kicked,
            RoomEnd.Password => CradleNoelsText.cradlenoels_client_password,
            RoomEnd.Ping => CradleNoelsText.cradlenoels_client_ping,
            RoomEnd.Version => CradleNoelsText.cradlenoels_client_version,
            RoomEnd.Closed => CradleNoelsText.cradlenoels_client_closed,
            RoomEnd.Started => CradleNoelsText.cradlenoels_room_started,
            RoomEnd.Timeout => CradleNoelsText.cradlenoels_client_timeout,
            RoomEnd.ModMismatch => CradleNoelsText.cradlenoels_client_mods,
            _ => CradleNoelsText.cradlenoels_client_lost
        };

        internal static void AfterTitleFrame(SceneTitleTemp title)
        {
            MatchFlow.ShowTitleNotice();
            if (returning != null)
            {
                returning.Poll();
                // Native TOP creates the logo meshes after its opening frames. START_GAME draws into them.
                if (title.state != SceneTitleTemp.STATE.TOP || title.MdLogo == null) return;
                session = returning;
                returning = null;
                session.RulesUpdated += RefreshGuestViews;
                if (session.End == RoomEnd.None)
                {
                    if (session.Room.Started) LaunchMatch(title);
                    else { RoomPanel.ViewModel = session.Room; title.changeState(roomState); }
                    return;
                }
            }
            // Poll both game instances even while a room overlay is open.
            session?.Poll();
            if (session?.HostLeftAlone == true)
            {
                StopSession();
                if (pageRuntime != null) ClosePage();
                if (title.state != SceneTitleTemp.STATE.TOP) title.changeState(SceneTitleTemp.STATE.TOP);
                return;
            }
            if (session?.End == RoomEnd.None && session.Room != null && session.Room.Started && title.state != SceneTitleTemp.STATE.START_GAME)
            {
                LaunchMatch(title);
                return;
            }
            if (session != null && session.End != RoomEnd.None)
            {
                var reason = session.End;
                StopSession();
                joinRoom.ViewModel.SetStatus(false, DisconnectText(reason));
                if (title.state != joinState) title.changeState(joinState);
                return;
            }
            if (title.state == joinState)
            {
                if (backRequested || CancelPressed())
                {
                    backRequested = false;
                    StopSession();
                    joinRoom.ViewModel.SetStatus(false, "");
                    ShowSelector(title);
                }
                else if (session?.InRoom == true)
                {
                    RoomPanel.ViewModel = session.Room;
                    joinRoom.ViewModel.SetStatus(false, "");
                    title.changeState(roomState);
                }
                return;
            }
            if (title.state == hostConfigState)
            {
                if (roomRequested != null)
                {
                    var requested = roomRequested;
                    roomRequested = null;
                    try
                    {
                        Attach(RoomSession.OpenHost(requested));
                        RoomPanel.ViewModel = session.Room;
                        title.changeState(roomState);
                    }
                    catch (System.Exception ex)
                    {
                        StopSession();
                        Plugin.Logger.LogDebug("Opening room: " + ex.Message);
                        HostConfig.ViewModel.Status = CradleNoelsText.cradlenoels_host_status_port_busy.Replace("&1", requested.Port.ToString());
                    }
                }
                else if (backRequested || CancelPressed())
                {
                    if (!backRequested)
                    {
                        SND.Ui.play("cancel");
                    }
                    backRequested = false;
                    ShowSelector(title);
                }
                return;
            }

            if (title.state == roomState)
            {
                if (ChatOverlay.BlocksInput) return;
                if (roomExitRequested || CancelPressed())
                {
                    if (!roomExitRequested)
                    {
                        SND.Ui.play("cancel");
                    }
                    roomExitRequested = false;
                    roomEditorRequested = RoomEditor.None;
                    title.changeState(SceneTitleTemp.STATE.TOP);
                }
                else if (roomEditorRequested != RoomEditor.None)
                {
                    OpenRoomEditor(title);
                }
                return;
            }

            if (title.state == roomEditorState)
            {
                if (session?.Room.Started == true && activeEditor == RoomEditor.PlayerProfile)
                {
                    roomReturnRequested = false;
                    roomEditorRequested = RoomEditor.None;
                    title.changeState(roomState);
                    return;
                }
                if (roomReturnRequested || CancelPressed())
                {
                    if (!roomReturnRequested)
                    {
                        SND.Ui.play("cancel");
                    }
                    roomReturnRequested = false;
                    if (activeEditor is RoomEditor.Map or RoomEditor.Enemies or RoomEditor.Weather)
                    {
                        roomEditorRequested = RoomEditor.Route;
                        OpenRoomEditor(title);
                    }
                    else title.changeState(roomState);
                }
                else if (roomEditorRequested != RoomEditor.None)
                {
                    OpenRoomEditor(title);
                }
                return;
            }

            if (title.state == SceneTitleTemp.STATE.DIFF_SELECT && title.BxDiff is MultiplayerModeSelector selector
                && selector.TryTakeChoice(out MultiplayerMode mode))
            {
                lastMode = mode;
                joinRoom.ViewModel.SetStatus(false, "");
                title.changeState(mode == MultiplayerMode.Host ? hostConfigState : joinState);
            }
        }

        private static void OpenRoomEditor(SceneTitleTemp title)
        {
            RoomViewModel roomViewModel = RoomPanel.ViewModel;
            var requested = roomEditorRequested;
            roomEditorRequested = RoomEditor.None;
            if (requested == RoomEditor.Map && (!roomViewModel.CanManage || route == null)) return;
            if (requested == RoomEditor.PlayerProfile && roomViewModel.Started) return;
            if (requested == RoomEditor.Enemies && route?.EnemiesCommand.CanExecute(null) != true) return;
            bool replace = title.state == roomEditorState;
            if (replace) CloseEditor();
            activeEditor = requested;
            try
            {
                switch (requested)
                {
                    case RoomEditor.PlayerProfile:
                        roomEditor = new PLAYERPROFILE { ViewModel = roomViewModel };
                        break;
                    case RoomEditor.Route:
                        if (route == null)
                            route = new RoomRouteViewModel(roomViewModel.Settings, RoomBattlefield.Load(), RoomCatalog.Read(RoomCategory.Enemies), roomViewModel.CanManage);
                        else route.Refresh();
                        roomEditor = new ROOMROUTE { ViewModel = route };
                        break;
                    case RoomEditor.Map:
                        bool append = appendRound;
                        roomEditor = new ROOMMAP { ViewModel = new RoomMapViewModel(append ? null : route.Slot.Battlefield,
                            route.Areas.Where(map => !map.IsBoss).ToArray(), map => route.ApplyMap(map, append)) };
                        break;
                    case RoomEditor.Weather:
                        if (route?.Slot == null) return;
                        roomEditor = roomViewModel.CanManage
                            ? new ROOMENTRIES { ViewModel = new RoomEntriesViewModel(route.Slot.Encounter.Weather, RoomCategory.Weather) }
                            : new ROOMCONTENTS { ViewModel = RoomContentsViewModel.For(RoomCategory.Weather, route.Slot.Encounter.Weather) };
                        break;
                    case RoomEditor.Enemies:
                        roomEditor = roomViewModel.CanManage
                            ? new ROOMENTRIES { ViewModel = new RoomEntriesViewModel(route.Slot.Encounter.Enemies, RoomCategory.Enemies) }
                            : new ROOMCONTENTS { ViewModel = RoomContentsViewModel.For(RoomCategory.Enemies, route.Slot.Encounter.Enemies) };
                        break;
                    case RoomEditor.Loadout:
                    case RoomEditor.Plugins:
                    case RoomEditor.Skills:
                    case RoomEditor.Magic:
                        roomEditor = CreateListEditor(roomViewModel, ListCategory(requested));
                        break;
                    case RoomEditor.PlayerState:
                        roomEditor = new PLAYERSTATE { ViewModel = roomViewModel };
                        break;
                }
                if (replace) ShowEditor(title);
                else title.changeState(roomEditorState);
            }
            catch (System.Exception ex)
            {
                CLAPI.Errors.Report(ex, "Preparing the room editor");
                if (replace) title.changeState(roomState);
                else route = null;
            }
        }

        internal static bool CancelPressed() => IN.isCancelPD() && !LabeledInputField.focus_exist;

        /// <summary>The item, plugin, skill or magic list of a room: editable for the host, read-only for guests.</summary>
        internal static ICUI CreateListEditor(RoomViewModel room, RoomCategory category)
        {
            var list = room.Settings.ListFor(category);
            return room.CanManage
                ? new ROOMENTRIES { ViewModel = new RoomEntriesViewModel(list, category) }
                : new ROOMCONTENTS { ViewModel = RoomContentsViewModel.For(category, list) };
        }

        /// <summary>Takes a pending request to open an editor of a room page: an item, plugin, skill or magic list, or the player state.</summary>
        internal static bool TryTakeEditorRequest(RoomViewModel room, out ICUI editor)
        {
            editor = null;
            if (roomEditorRequested == RoomEditor.PlayerState)
            {
                roomEditorRequested = RoomEditor.None;
                editor = new PLAYERSTATE { ViewModel = room };
                return true;
            }
            if (roomEditorRequested is not (RoomEditor.Loadout or RoomEditor.Plugins or RoomEditor.Skills or RoomEditor.Magic)) return false;
            editor = CreateListEditor(room, ListCategory(roomEditorRequested));
            roomEditorRequested = RoomEditor.None;
            return true;
        }

        /// <summary>Takes a pending back request (a page's back button or an editor's).</summary>
        internal static bool TryTakeReturnRequest()
        {
            bool requested = roomReturnRequested;
            roomReturnRequested = false;
            return requested;
        }

        /// <summary>Drops pending page requests; the simulation lobby's page calls this when it closes.</summary>
        internal static void ClearRoomRequests()
        {
            roomEditorRequested = RoomEditor.None;
            roomReturnRequested = false;
        }

        private static RoomCategory ListCategory(RoomEditor editor) => editor switch
        {
            RoomEditor.Plugins => RoomCategory.Plugins,
            RoomEditor.Skills => RoomCategory.Skills,
            RoomEditor.Magic => RoomCategory.Magic,
            _ => RoomCategory.Items
        };

        internal static void ReleaseTitle(SceneTitleTemp title)
        {
            if (pageTitle == title)
            {
                StopSession();
                ClosePage();
                backRequested = false;
                roomExitRequested = false;
                roomReturnRequested = false;
                roomEditorRequested = RoomEditor.None;
                roomEditor = null;
                roomRequested = null;
            }
        }
    }
}
