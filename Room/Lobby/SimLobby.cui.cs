using nel;

namespace CradleNoels.Room.Lobby;

internal partial class SIMLOBBY
{
    private void BindLobby(UiBoxDesigner designer)
    {
        // Left of centre, like the room page, so the chat log does not cover it.
        designer.positionD(-130f, 0f);
        // Each generated PlayerRow begins with its native nickname label.
        for (int i = 0; i < ViewModel.Players.Count; i++)
        {
            var row = PlayerList.getTab("PlayerRow#" + i);
            var label = (XX.FillBlock)row.Row.GetBlockByIndex(0);
            NicknameBadge.Bind(label, ViewModel.Players[i].Player);
        }
    }
}
