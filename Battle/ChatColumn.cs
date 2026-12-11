using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using XX;

namespace CradleNoels.Battle;

/// <summary>
/// The chat inside a CUI window: a scrolling log and an input field, declared in the .cui as the panel <c>ChatLog</c> and the
/// input <c>ChatInput</c>. The room page, the simulation lobby and the settlement page each have one. Their windows are
/// built again now and then, so the column outlives the controls and keeps the half-written message.
/// </summary>
internal sealed class ChatColumn
{
    private static readonly List<ChatColumn> columns = new();

    private readonly Func<bool> live;
    private readonly bool enterOpens;
    private Designer log;
    private LabeledInputField input;
    private RoomSession session;
    private ImeGuard ime;
    private long revision;
    private string draft = "";
    private bool openChat, reopen, swallow, enterHeld;

    /// <summary>Called after a message was sent.</summary>
    internal Action Sent;

    /// <param name="live">Whether the window holding the column is the one in use: not hidden, dimmed or behind a dialog.</param>
    /// <param name="enterOpens">Whether Enter starts typing; without it Enter stays the game's confirm key.</param>
    internal ChatColumn(Func<bool> live, bool enterOpens)
    {
        this.live = live;
        this.enterOpens = enterOpens;
        columns.Add(this);
    }

    private bool Built => input != null && !input.destructed && log != null;
    private bool Focused => Built && LabeledInputField.CurFocused == input;

    // Not with a pad: it leaves the field with the game's cancel key, which has to get through (the game's own text fields
    // make the same exception).
    private bool Busy => openChat || reopen || swallow || Focused && !IN.isPadMode();

    /// <summary>A column's field owns the keyboard: the game must not read the keys.</summary>
    internal static bool Typing
    {
        get
        {
            foreach (var column in columns)
                if (column.Busy) return true;
            return false;
        }
    }

    internal string Draft
    {
        set
        {
            draft = value ?? "";
            if (Built) input.setValue(draft);
        }
    }

    /// <summary>Takes over the controls of a freshly built window. Call after every build.</summary>
    internal void Attach(Designer log, LabeledInputField input, RoomSession session)
    {
        if (this.session != null && this.session != session) draft = "";
        this.log = log;
        this.input = input;
        this.session = session;
        log.item_margin_y_px = 4f;
        input.max_len = RoomSession.ChatLimit;
        // Taking the focus again must not select the draft, or the next key would replace it.
        input.auto_switch_first_carret = false;
        input.addReturnFn(Send);
        if (draft.Length > 0) input.setValue(draft);
        revision = -1;
        Append();
    }

    /// <summary>
    /// Ends the typing, which releases the field's input lock. Call before the window is hidden, rebuilt or destroyed.
    /// With <paramref name="resume"/> the field built next takes the focus again.
    /// </summary>
    internal void Suspend(bool resume = false)
    {
        openChat = reopen = false;
        if (!Focused) return;
        draft = input.text;
        reopen = resume;
        try { input.Blur(); }
        catch (NullReferenceException) { Plugin.Logger.LogDebug("The chat field was already gone."); }
    }

    internal void Dispose()
    {
        Suspend();
        columns.Remove(this);
        ime?.Dispose();
        ime = null;
    }

    /// <summary>Called from the game's key reading, before any window acts on this frame's keys.</summary>
    internal static void ReadKeys(Keyboard keyboard)
    {
        foreach (var column in columns) column.Read(keyboard);
    }

    /// <summary>Every frame.</summary>
    internal static void TickAll()
    {
        foreach (var column in columns) column.Tick();
    }

    private void Read(Keyboard keyboard)
    {
        bool enter = keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed;
        bool escape = keyboard.escapeKey.isPressed;
        // The key that leaves the field is still down once it has lost the focus; the game must not see that either.
        if (Focused && (enter || escape)) swallow = true;
        if (!enter && !escape) swallow = false;
        // Enter opens the chat instead of pressing the selected button. The field is focused once the key is up, or the
        // same press would send it straight away. Another field with the focus keeps its Enter.
        if (enterOpens && enter && !enterHeld && Built && LabeledInputField.CurFocused == null && live()) openChat = true;
        if (!enter && (openChat || reopen))
        {
            if (Built && live()) input.SelectAndFocus();
            openChat = reopen = false;
        }
        enterHeld = enter;
    }

    private void Tick()
    {
        if (Focused) draft = input.text;
        if (Built && live()) Append();
        // The Enter that sends is still down when the field has already blurred, so the guard outlives the focus.
        bool wanted = openChat || reopen || swallow || Focused;
        if (wanted && ime == null) ime = new ImeGuard();
        else if (!wanted && ime != null)
        {
            ime.Dispose();
            ime = null;
        }
    }

    private void Append()
    {
        if (session == null || session.ChatRevision == revision) return;
        var scroll = log.getScrollBox();
        bool follow = revision < 0 || scroll == null || scroll.moveable_y <= 0f || scroll.scroll_y >= 0.98f;
        int fresh = revision < 0 ? session.Chat.Count : (int)Math.Min(session.ChatRevision - revision, session.Chat.Count);
        // Lines are added one by one: rebuilding the window would take the half-typed message with it.
        for (int i = session.Chat.Count - fresh; i < session.Chat.Count; i++)
        {
            var line = session.Chat[i];
            string text = line.Display;
            log.addP(new DsnDataP("", false)
            {
                text = string.IsNullOrEmpty(text) ? " " : text,
                size = 14f,
                alignx = ALIGN.LEFT,
                swidth = log.use_w,
                sheight = 0f,
                text_auto_wrap = true,
                TxCol = line.Kind == ChatKind.Player ? new Color32(85, 76, 74, 255) : new Color32(160, 96, 28, 255),
            });
            log.Br();
        }
        revision = session.ChatRevision;
        log.rowRemakeCheck(true);
        if (follow) scroll?.setScrollLevelTo(0f, 1f);
    }

    private bool Send(LabeledInputField field)
    {
        swallow = enterHeld = true;
        // This Enter only ended a composition of the input method.
        if (ime?.OwnsEnter == true)
        {
            reopen = true;
            return true;
        }
        session?.SendChat(field.text);
        draft = "";
        field.setValue("", call_changed_delay: false, force_fine_skin_text: true);
        Sent?.Invoke();
        return true;
    }
}
