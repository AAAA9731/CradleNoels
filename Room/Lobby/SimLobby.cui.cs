using nel;

namespace CradleNoels.Room.Lobby;

internal partial class SIMLOBBY
{
    private void BindLobby(UiBoxDesigner designer)
    {
        SimBattlePanel.Chat.Attach(ChatLog, ChatInput, SimBattle.Session);
        // Each generated PlayerRow begins with its native nickname label.
        for (int i = 0; i < ViewModel.Players.Count; i++)
        {
            var row = PlayerList.getTab("PlayerRow#" + i);
            var label = (XX.FillBlock)row.Row.GetBlockByIndex(0);
            NicknameBadge.Bind(label, ViewModel.Players[i].Player);
        }
    }
}
