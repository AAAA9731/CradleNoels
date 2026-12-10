using System;
using CradleNoels.Localization;
using nel;
using UnityEngine;
using UnityEngine.InputSystem;
using XX;

namespace CradleNoels.Battle;

internal static class ChatOverlay
{
    private const string Field = "CradleNoelsChatText";
    private static RoomSession session;
    private static bool editing, focus, lobby, returnHeld;
    private static int blockFrame = -1, openFrame;
    private static string draft = "";
    private static Vector2 scroll;
    private static long revision = -1;
    private static float lastHeight, lastWidth;
    private static string language;
    private static readonly System.Collections.Generic.List<(string Text, float Top, float Height, bool System)> rows = new();
    private static GUIStyle line, system, field, title;
    private static Keyboard imeKeyboard;
    private static bool composing;
    private static int imeCommitFrame = -1;
    internal static bool BlocksInput => session != null && (editing || Time.frameCount == blockFrame);

    private static bool Bind()
    {
        var current = MatchFlow.BattleChat ?? TitleFlow.LobbyChat;
        bool isLobby = current != null && (MatchFlow.BattleChat == null || SimBattlePanel.LobbyShown);
        if (session != current || lobby != isLobby)
        {
            Close(false);
            session = current;
            lobby = isLobby;
            revision = -1;
            scroll = Vector2.zero;
            blockFrame = -1;
        }
        return session?.InRoom == true;
    }

    private static void Start()
    {
        editing = focus = true;
        openFrame = Time.frameCount;
        imeKeyboard = Keyboard.current;
        if (imeKeyboard != null)
        {
            imeKeyboard.onIMECompositionChange += Composition;
            imeKeyboard.SetIMEEnabled(true);
        }
    }

    internal static void EndEditing() => Close(false);

    private static void Composition(UnityEngine.InputSystem.LowLevel.IMECompositionString value)
    {
        if (composing && value.Count == 0) imeCommitFrame = Time.frameCount;
        composing = value.Count > 0;
    }

    private static void Close(bool send)
    {
        if (send && editing) session?.SendChat(draft);
        if (imeKeyboard != null)
        {
            imeKeyboard.onIMECompositionChange -= Composition;
            imeKeyboard.SetIMEEnabled(false);
            imeKeyboard = null;
        }
        if (editing) blockFrame = Time.frameCount;
        composing = false; editing = focus = false; draft = "";
    }

    internal static void ReadKeys()
    {
        if (!Bind() || Keyboard.current is not Keyboard kb) return;
        bool held = kb.enterKey.isPressed || kb.numpadEnterKey.isPressed;
        if (!lobby && !MatchFlow.Settled && !editing && held && !returnHeld && Time.frameCount != blockFrame) Start();
        returnHeld = held;
    }

    internal static void Draw()
    {
        if (!Bind() || MatchFlow.Settled) return;
        var previousMatrix = GUI.matrix;
        int previousDepth = GUI.depth;
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        if (scale <= 0f) return;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1280f * scale) * 0.5f, (Screen.height - 720f * scale) * 0.5f), Quaternion.identity, new Vector3(scale, scale, 1));
        GUI.depth = -500;
        try
        {
            bool portraitRight = CFGSP.uipic_lr == CFGSP.UIPIC_LR.R;
            Rect box = lobby ? new Rect(960, 76, 300, 568) : new Rect(portraitRight ? 18 : 902, 442, 360, 210);
            DrawPanel(box, lobby, settlement: false, interactive: true);
        }
        finally { GUI.depth = previousDepth; GUI.matrix = previousMatrix; }
    }

    internal static void DrawSettlement(Rect box, bool interactive)
    {
        if (Bind()) DrawPanel(box, true, settlement: true, interactive: interactive);
    }

    private static void DrawPanel(Rect box, bool showInput, bool settlement, bool interactive)
    {
        line ??= new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = false, padding = new RectOffset(2, 2, 1, 1) };
        system ??= new GUIStyle(line) { normal = { textColor = new Color(1f, 0.85f, 0.57f) } };
        title ??= new GUIStyle(line) { fontSize = 17, fontStyle = FontStyle.Bold };
        field ??= new GUIStyle(GUI.skin.textField) { fontSize = 16, richText = false };
        GUI.Box(box, GUIContent.none);
        float left = box.x + 10, width = box.width - 20;
        float top = box.y + 7;
        if (showInput) { GUI.Label(new Rect(left, top, width, 24), CradleNoelsText.cradlenoels_chat, title); top += 33; }
        var viewport = new Rect(left, top, width, box.yMax - top - (showInput || editing ? 48 : 9));
        float contentWidth = width - 22;
        string locale = TX.getCurrentFamilyName();
        if (session.ChatRevision != revision || contentWidth != lastWidth || locale != language)
        {
            bool follow = revision < 0 || scroll.y >= lastHeight - viewport.height - 5f;
            rows.Clear();
            lastHeight = 0;
            foreach (var m in session.Chat)
            {
                string text = m.Display;
                var rowStyle = m.Kind == ChatKind.Player ? line : system;
                float h = Mathf.Max(22, rowStyle.CalcHeight(new GUIContent(text), contentWidth) + 3);
                rows.Add((text, lastHeight, h, m.Kind != ChatKind.Player));
                lastHeight += h;
            }
            if (follow) scroll.y = Mathf.Max(0, lastHeight - viewport.height);
            revision = session.ChatRevision; lastWidth = contentWidth; language = locale;
        }
        scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0, 0, contentWidth, Mathf.Max(lastHeight, viewport.height)), false, false);
        foreach (var row in rows)
            if (row.Top + row.Height >= scroll.y && row.Top <= scroll.y + viewport.height)
                GUI.Label(new Rect(0, row.Top, contentWidth, row.Height), row.Text, row.System ? system : line);
        GUI.EndScrollView();
        if (showInput || editing)
        {
            var input = new Rect(left, box.yMax - 39, width, 30);
            DrawInput(input, settlement, interactive);
        }
    }

    private static void DrawInput(Rect rect, bool settlement, bool interactive)
    {
        var ev = Event.current;
        if (!interactive) { GUI.Label(rect, draft, field); return; }
        if (ev.type == EventType.MouseDown && (lobby || settlement) && editing && ev.mousePosition.x < rect.x - 10) Close(false);
        if (!editing)
        {
            if (settlement && ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter))
            {
                Start();
                ev.Use();
            }
            else if (ev.type == EventType.MouseDown && rect.Contains(ev.mousePosition)) Start();
            else { GUI.Box(rect, CradleNoelsText.cradlenoels_chat_input, field); return; }
        }
        if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter || ev.keyCode == KeyCode.Escape))
        {
            if (!composing && imeCommitFrame != Time.frameCount && (ev.keyCode == KeyCode.Escape || Time.frameCount != openFrame))
            {
                Close(ev.keyCode != KeyCode.Escape);
                GUI.FocusControl(null);
            }
            ev.Use();
            return;
        }
        GUI.SetNextControlName(Field);
        draft = GUI.TextField(rect, draft, RoomSession.ChatLimit, field);
        if (focus && ev.type == EventType.Repaint) { GUI.FocusControl(Field); focus = false; }
    }
}
