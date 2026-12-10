using CradleLoader.UI;
using nel;

namespace CradleNoels.Room.Lobby;

internal partial class PLAYERSTATE
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => CradleNoels.Title.TitleFlow.PrepareEditorWindow(GetUIWindow(source));

    private void BindPlayerState(UiBoxDesigner designer)
    {
        StartHpInput.max = 100;
        StartMpInput.max = 100;
        StartCrackInput.max = 21;
    }
}
