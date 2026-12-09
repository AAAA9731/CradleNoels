using UnityEngine;

namespace CradleNoels.Battle;

/// <summary>Runs the match every frame, in the title screen and in the game alike.</summary>
internal sealed class MatchDriver : MonoBehaviour
{
    private void Update() => MatchFlow.Tick();
}
