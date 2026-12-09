using UnityEngine;

namespace CradleNoels.Room.Lobby;

/// <summary>Plays the preview frames of the selected skin; each frame is its own image, so this swaps them.</summary>
internal sealed class PreviewAnimator : MonoBehaviour
{
    private const float FramesPerSecond = 6f;

    private System.Action<int> show;
    private int frame = -1;

    internal static int CurrentFrame => (int)(Time.unscaledTime * FramesPerSecond) % NoelSkins.PreviewFrames;

    internal void Bind(System.Action<int> showFrame)
    {
        show = showFrame;
        frame = CurrentFrame;
        show(frame);
    }

    private void Update()
    {
        int next = CurrentFrame;
        if (show == null || next == frame) return;
        frame = next;
        show(frame);
    }
}
