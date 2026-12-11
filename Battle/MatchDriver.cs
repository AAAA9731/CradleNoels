using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>
/// Runs the match and the remote players every frame, in the title screen and in the game alike. The game removes ordinary
/// objects when it changes scene, so the object is hidden and never saved (as BepInEx does for its own), and is made again if it is gone.
/// </summary>
internal sealed class MatchDriver : MonoBehaviour
{
    private static GameObject host;

    /// <summary>Creates the driver if it does not exist (any more).</summary>
    internal static void Ensure()
    {
        if (host != null) return;
        host = new GameObject("CradleNoelsDriver") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(host);
        host.AddComponent<MatchDriver>();
        Plugin.Logger.LogInfo("Started the frame driver.");
    }

    private void OnGUI() => ChatOverlay.Draw();
    private void LateUpdate() => ResultPage.ShowCursor();

    private void Update()
    {
        MatchFlow.Tick();
        ResultPage.Tick();
        ChatColumn.TickAll();
        SimBattlePanel.Tick();
        TitleFlow.TickClosingPage();
        if (!MatchFlow.Settled) ShadowNoels.Tick();
        if (!MatchClock.Running && !MatchFlow.LocalDown && !MatchFlow.Settled) WormWalls.Tick();
    }
}
