using nel;

namespace CradleNoels.Room.Lobby;

partial class ROOMPANEL
{
    private void BindRoom(UiBoxDesigner designer)
    {
        CradleNoels.Title.TitleFlow.RoomChat.Attach(ChatLog, ChatInput, CradleNoels.Title.TitleFlow.CurrentRoom);
        CradleNoels.Title.TitleFlow.RestoreRoomDimming(designer);
        // Each generated PlayerRow begins with its native nickname label.
        for (int i = 0; i < ViewModel.Players.Count; i++)
        {
            var row = PlayerList.getTab("PlayerRow#" + i);
            var label = (XX.FillBlock)row.Row.GetBlockByIndex(0);
            NicknameBadge.Bind(label, ViewModel.Players[i]);
        }
        var settings = ViewModel.Settings;
        InitialDangerInput.max = settings.DangerCap;
        DangerPerRoundInput.max = settings.DangerCap;
        UnlockDangerCapButton.addClickFn(_ =>
        {
            InitialDangerInput.max = settings.DangerCap;
            DangerPerRoundInput.max = settings.DangerCap;
            return true;
        });
    }
}
