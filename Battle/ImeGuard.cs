using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CradleNoels.Battle;

/// <summary>While alive, input methods are on for text fields, and the Enter that only ends a composition can be told apart.</summary>
internal sealed class ImeGuard : IDisposable
{
    private readonly Keyboard keyboard;
    private bool composing;
    private int commitFrame = -1;

    internal ImeGuard()
    {
        keyboard = Keyboard.current;
        if (keyboard == null) return;
        keyboard.onIMECompositionChange += Composition;
        keyboard.SetIMEEnabled(true);
    }

    /// <summary>True while this frame's Enter belongs to the input method, not to the field.</summary>
    internal bool OwnsEnter => composing || commitFrame == Time.frameCount;

    private void Composition(IMECompositionString value)
    {
        if (composing && value.Count == 0) commitFrame = Time.frameCount;
        composing = value.Count > 0;
    }

    public void Dispose()
    {
        if (keyboard == null) return;
        keyboard.onIMECompositionChange -= Composition;
        keyboard.SetIMEEnabled(false);
    }
}
