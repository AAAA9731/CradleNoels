using System;
using CradleLoader;
using CradleLoader.Drawing;
using CradleLoader.Res;
using CradleLoader.UI;
using nel;
using UnityEngine;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The settlement page: the CUI window <c>Result.cui</c> over the stopped battlefield. The window runs on the game's global input
/// loop, so it stays alive while the match clock holds the world still; the scores, the ready button and the chat are in it.
/// </summary>
internal sealed class ResultPage : IDisposable
{
    private const string CursorKey = "CRADLENOELS_RESULT";
    // The attack and confirm keys are the same, so a player still fighting must not confirm by accident.
    private const float OpenSeconds = .5f, CloseSeconds = .3f;
    private static ResultPage active;

    private readonly RoomSession room;
    private readonly ResultViewModel model;
    private readonly RESULT window;
    private readonly CUIRuntime runtime;
    private readonly IResourceLease<MImage> panorama;
    private readonly DrawingSurface dim;
    private readonly ChatColumn chat;
    private bool artAdded;
    private readonly bool cursorVisible;
    private readonly CursorLockMode cursorLock;
    private readonly float openedAt = Time.unscaledTime;
    private float closingAt = -1f;

    private bool Closing => closingAt >= 0;
    private bool Open => !Closing && Time.unscaledTime - openedAt >= OpenSeconds;
    internal static bool CloseComplete => active == null || active.Closing && Time.unscaledTime - active.closingAt >= CloseSeconds;

    internal ResultPage(RoomSession room)
    {
        this.room = room;
        // The simulator's garage has no settlement panorama.
        if (!string.IsNullOrEmpty(MatchFlow.Field?.ImagePath))
        {
            try { panorama = CLAPI.Res.For(Plugin.PluginInstance.Info.Metadata.GUID).MountDefault().Image(MatchFlow.Field.ImagePath); }
            catch (Exception e) { Plugin.Logger.LogDebug("Settlement panorama: " + e.Message); }
        }
        string draft = ChatOverlay.TakeDraft();
        window = new RESULT();
        model = window.ViewModel;
        model.Load(room);
        model.Refresh(open: false, closing: false);
        window.Rebuilt += Fill;
        dim = Dim();
        // The scores are final and the page stays until the world is left.
        HudCover.Hide(CursorKey);
        chat = new ChatColumn(() => Open, enterOpens: true) { Sent = () => window.ActionButton.Select(), Draft = draft };
        cursorVisible = Cursor.visible;
        cursorLock = Cursor.lockState;
        CURS.getCC(CursorKey, no_make: false).priority = -1;
        CURS.Set(CursorKey, "select");
        runtime = new CUIRuntime(window) { HoldsUiInput = true };
        active = this;
        try
        {
            runtime.Show();
            runtime.Focus();
            window.ActionButton.Select();
        }
        catch
        {
            Dispose();
            throw;
        }
        ShowCursor();
    }

    private static DrawingSurface Dim()
    {
        var surface = DrawingAPI.CreateSurface(new DrawingSurfaceOptions
        {
            Space = DrawSpace.Screen,
            Plane = DrawPlane.Hud,
            Lifetime = DrawLifetime.Manual,
            DebugName = "CradleNoelsResultDim",
        });
        // Far larger than the screen, whatever its shape.
        surface.Add(context => context.DrawPath(new DrawPath()
                .MoveTo(new DrawPoint(-2000f, -1200f)).LineTo(new DrawPoint(2000f, -1200f))
                .LineTo(new DrawPoint(2000f, 1200f)).LineTo(new DrawPoint(-2000f, 1200f)).Close(),
            new DrawPathStyle { Fill = DrawPaint.FromArgb(0x851F1C1Au) }));
        return surface;
    }

    // Runs after every build of the window: what a .cui cannot declare.
    private void Fill(UiBoxDesigner designer)
    {
        window.Scores.item_margin_y_px = 3f;
        window.Scores.rowRemakeCheck(true);
        chat.Attach(window.ChatLog, window.ChatInput, room);
        artAdded = false;
        AddArt();
    }

    // Tried again every frame until the picture is loaded.
    private void AddArt()
    {
        if (artAdded || !(panorama?.Value?.Tx is Texture image) || image.width <= 0 || image.height <= 0) return;
        artAdded = true;
        // Cropped to fill the box, like the room page's map pictures.
        const float width = 320f, height = 92f;
        float scale = Mathf.Max(width / image.width, height / image.height);
        float w = width / scale, h = height / scale;
        window.Art.addImg(new DsnDataImg
        {
            MI = panorama.Value, scale = scale, swidth = width, sheight = height,
            UvRect = new Rect((image.width - w) * 0.5f, (image.height - h) * 0.5f, w, h),
        });
    }

    /// <summary>Every frame.</summary>
    internal static void Tick()
    {
        if (active == null) return;
        // The game's UI is normally run by the scene, which stands still now: without this the picture would not slide away.
        if (MatchClock.Running && UIBase.Instance != null) UIBase.Instance.run(Time.unscaledDeltaTime * 60f);
        active.model.Refresh(active.Open, active.Closing);
        if (!active.Closing) active.AddArt();
    }

    internal static void BeginClose()
    {
        if (active == null || active.Closing) return;
        active.closingAt = Time.unscaledTime;
        active.chat.Suspend();
        active.model.Refresh(open: false, closing: true);
        active.runtime.Hide();
        if (active.dim?.IsDisposed == false) active.dim.Visible = false;
    }

    internal static void ShowCursor()
    {
        if (active == null) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Dispose()
    {
        if (active != this) return;
        chat.Dispose();
        active = null;
        window.Rebuilt -= Fill;
        TitleFlow.Discard(runtime);
        dim?.Dispose();
        panorama?.Dispose();
        CURS.Rem(CursorKey);
        HudCover.Restore(CursorKey);
        Cursor.lockState = cursorLock;
        Cursor.visible = cursorVisible;
    }
}
