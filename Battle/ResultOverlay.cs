using System;
using System.Linq;
using nel;
using CradleLoader;
using CradleLoader.Res;
using CradleNoels.Localization;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

internal sealed class ResultOverlay : IDisposable
{
    private const string CursorKey = "CRADLENOELS_RESULT";
    private const int Width = 788, Height = 504;
    private const int SidebarX = Width + 14, SidebarWidth = 304, TotalWidth = SidebarX + SidebarWidth;
    private const float OpenSeconds = UiBox.WH_ANIMATE_MAXT / 60f, CloseSeconds = .22f;
    private static Color Ink => NEL.ColText;
    private static Color Rule => UiBox.ColEmb;
    private static Color Paper => UiBox.ColTop;
    private static Color Shade => UiBox.ColBottom;
    private static Color Focus => NEL.ColFocus;
    private readonly float openedAt = Time.unscaledTime;
    private float closingAt = -1f;
    private readonly int index;
    private bool Closing => closingAt >= 0;
    private bool Interactive => !Closing && Time.unscaledTime - openedAt >= OpenSeconds;

    internal static bool CloseComplete => active == null || active.Closing && Time.unscaledTime - active.closingAt >= CloseSeconds;
    internal static void BeginClose()
    {
        if (active == null || active.Closing) return;
        active.closingAt = Time.unscaledTime;
        ChatOverlay.EndEditing();
    }
    private static ResultOverlay active;
    private readonly RoomSession room;
    private readonly bool cursorVisible;
    private readonly CursorLockMode cursorLock;
    private readonly RoundScore[] rounds;
    private readonly PlayerScore[] totals;
    private readonly IResourceLease<MImage> panorama;
    private GUIStyle headline, section, body, number, small, button;
    private Vector2 scroll;

    internal ResultOverlay(RoomSession room)
    {
        this.room = room;
        index = room.RoundIndex;
        rounds = (room.SeriesEnds ? room.History : room.History.Where(r => r.Index == room.RoundIndex)).ToArray();
        if (room.SeriesEnds) totals = RoundScore.Totals(rounds).ToArray();
        // The simulator's garage has no settlement panorama.
        if (!string.IsNullOrEmpty(MatchFlow.Field?.ImagePath))
        {
            try { panorama = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault().Image(MatchFlow.Field.ImagePath); }
            catch (Exception e) { Plugin.Logger.LogDebug("Settlement panorama: " + e.Message); }
        }
        cursorVisible = Cursor.visible;
        cursorLock = Cursor.lockState;
        active = this;
        CURS.getCC(CursorKey, no_make: false).priority = -1;
        CURS.Set(CursorKey, "select");
        ShowCursor();
    }

    internal static void ShowCursor()
    {
        if (active == null) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    internal static void Draw()
    {
        if (active == null) return;
        var matrix = GUI.matrix;
        int depth = GUI.depth;
        float scale = Mathf.Min(Screen.width / (TotalWidth + 32f), Screen.height / (Height + 40f));
        if (scale <= 0) return;
        var color = GUI.color;
        float t = active.Closing ? 1f - Mathf.Clamp01((Time.unscaledTime - active.closingAt) / CloseSeconds)
            : Mathf.Clamp01((Time.unscaledTime - active.openedAt) / OpenSeconds);
        float reveal = t * t * (3f - 2f * t);
        GUI.depth = -100;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(.12f, .11f, .10f, .52f * reveal));
            float sx = scale * Mathf.Lerp(.82f, 1f, reveal), sy = scale * Mathf.Lerp(.38f, 1f, reveal);
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - TotalWidth * sx) / 2, (Screen.height - Height * sy) / 2),
                Quaternion.identity, new Vector3(sx, sy, 1));
            GUI.color = new Color(color.r, color.g, color.b, color.a * reveal);
            GUI.ModalWindow(0x434e53, new Rect(0, 0, TotalWidth, Height), active.Window, "", GUIStyle.none);
        }
        finally { GUI.depth = depth; GUI.matrix = matrix; GUI.color = color; }
    }

    private static void Fill(Rect rect, Color color)
    {
        var saved = GUI.color;
        GUI.color = saved * color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = saved;
    }

    private static GUIStyle TextStyle(int size, Color color, bool bold = false, bool centered = false) =>
        new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, normal = { textColor = color },
            clipping = TextClipping.Clip, richText = false, wordWrap = false, padding = new RectOffset() };

    private void Window(int id)
    {
        headline ??= TextStyle(32, Ink, true);
        section ??= TextStyle(18, Ink, true);
        body ??= TextStyle(16, Ink);
        number ??= TextStyle(16, Ink, centered: true);
        small ??= TextStyle(14, Ink);
        button ??= TextStyle(17, Ink, true, true);

        ChatOverlay.DrawSettlement(new Rect(SidebarX, 0, SidebarWidth, Height), Interactive);

        Fill(new Rect(0, 0, Width, Height), Rule);
        Fill(new Rect(1, 1, Width - 2, Height - 2), Paper);
        Fill(new Rect(2, 2, Width - 4, 105), Shade);
        if (panorama?.Value?.Tx is Texture image)
        {
            var art = new Rect(496, 2, Width - 498, 105);
            GUI.DrawTexture(art, image, ScaleMode.ScaleAndCrop);
            Fill(art, new Color(.17f, .11f, .18f, .25f));
        }
        Fill(new Rect(2, 107, Width - 4, 2), Rule);
        var latest = rounds.LastOrDefault();
        string progress = $"{index + 1:D2} / {room.Room.Settings.RoundCount:D2}";
        GUI.Label(new Rect(28, 12, 455, 24), $"{room.Room.Settings.MainModeLabel}    ◇    {progress}", small);
        string title = totals != null || latest == null ? CradleNoelsText.cradlenoels_result : Outcome(latest);
        headline.fontSize = 32;
        float titleWidth = headline.CalcSize(new GUIContent(title)).x;
        if (titleWidth > 456) headline.fontSize = Math.Max(16, (int)(32 * 456 / titleWidth));
        GUI.Label(new Rect(27, 35, 460, 44), title, headline);
        GUI.Label(new Rect(29, 78, 452, 23), latest?.Map ?? "", small);

        const float contentWidth = Width - 76;
        var view = new Rect(25, 122, Width - 49, 306);
        float height = rounds.Sum(r => TableHeight(r.Players.Count, totals != null));
        if (totals != null) height += TableHeight(totals.Length, true);
        scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, contentWidth, Mathf.Max(view.height, height)), false, height > view.height);
        float y = 0;
        foreach (var round in rounds)
        {
            if (totals != null)
            {
                GUI.Label(new Rect(3, y, 432, 32), $"{round.Index + 1:D2}   {round.Map}", section);
                GUI.Label(new Rect(439, y, contentWidth - 439, 32), Outcome(round), body);
                y += 36;
            }
            Table(ref y, round.Players.Values.OrderBy(p => p.Id), contentWidth, round.Index == index);
        }
        if (totals != null)
        {
            GUI.Label(new Rect(3, y, contentWidth, 32), CradleNoelsText.cradlenoels_totals, section);
            y += 36;
            Table(ref y, totals, contentWidth, true);
        }
        GUI.EndScrollView();
        Footer();
    }

    private static float TableHeight(int count, bool heading) => (heading ? 36 : 0) + 28 + count * 32 + 14;

    private void Table(ref float y, System.Collections.Generic.IEnumerable<PlayerScore> players, float width, bool showReady)
    {
        var settings = room.Room.Settings;
        float kdaX = settings.UsesEnemies ? width - 280 : width - 140;
        GUI.Label(new Rect(12, y, 250, 26), CradleNoelsText.cradlenoels_room_players, small);
        if (settings.HasPlayerCombat) GUI.Label(new Rect(kdaX, y, 140, 26), "K / D / A", number);
        if (settings.UsesEnemies) GUI.Label(new Rect(width - 140, y, 140, 26), CradleNoelsText.cradlenoels_defeated, number);
        y += 28;
        foreach (var p in players)
        {
            bool local = p.Id == room.Room.LocalPlayer.Id;
            Fill(new Rect(0, y, width, 30), local ? Focus : Shade);
            if (local) Fill(new Rect(0, y, 3, 30), Rule);
            string side = settings.UsesFactions && p.Side > 0 ? $"[{RoundScore.SideLabel(p.Side)}]   " : "";
            if (showReady && (Closing ? room.Room.Players.Any(member => member.Id == p.Id) : room.IsResultReady(p.Id)))
                GUI.Label(new Rect(7, y, 25, 30), RoomPlayer.ReadyMark, number);
            GUI.Label(new Rect(36, y, kdaX - 38, 30), side + p.DisplayName, body);
            if (settings.HasPlayerCombat) GUI.Label(new Rect(kdaX, y, 140, 30), $"{p.Kills}  /  {p.Deaths}  /  {p.Assists}", number);
            if (settings.UsesEnemies) GUI.Label(new Rect(width - 140, y, 140, 30), p.Monsters.ToString(), number);
            y += 32;
        }
        y += 14;
    }

    private void Footer()
    {
        Fill(new Rect(2, 440, Width - 4, 62), Shade);
        int ready = Closing ? room.Room.Players.Count : room.ReadyCount;
        float fraction = (float)ready / Math.Max(1, room.Room.Players.Count);
        GUI.Label(new Rect(28, 445, 375, 30), $"{CradleNoelsText.cradlenoels_room_ready}     {ready} / {room.Room.Players.Count}", body);
        Fill(new Rect(28, 481, 220, 3), Paper);
        Fill(new Rect(28, 481, 220 * fraction, 3), Ink);
        string action = Closing || room.Confirmed ? CradleNoelsText.cradlenoels_resultwait
            : totals != null ? CradleNoelsText.cradlenoels_backroom : CradleNoelsText.cradlenoels_room_ready;
        var hit = new Rect(Width - 276, 450, 248, 40);
        Color face = room.Confirmed || Closing ? Shade : hit.Contains(Event.current.mousePosition) ? Focus : Paper;
        Fill(hit, Rule);
        Fill(new Rect(hit.x + 1, hit.y + 1, hit.width - 2, hit.height - 2), face);
        if (room.Confirmed || !Interactive) GUI.Label(hit, action, button);
        else if (GUI.Button(hit, action, button)) room.ConfirmResult();
    }

    private string Outcome(RoundScore round) => ChatLine.Outcome(round, room.Room.Settings.FreeForAll).Display;

    public void Dispose()
    {
        if (active != this) return;
        ChatOverlay.EndEditing();
        active = null;
        panorama?.Dispose();
        CURS.Rem(CursorKey);
        Cursor.lockState = cursorLock;
        Cursor.visible = cursorVisible;
    }
}
