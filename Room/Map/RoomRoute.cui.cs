using CradleLoader.UI;
using CradleNoels.Title;
using nel;

namespace CradleNoels.Room.Map;

internal partial class ROOMROUTE
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => TitleFlow.PrepareEditorWindow(GetUIWindow(source));

    private void BindRoute(UiBoxDesigner designer)
    {
        var preview = designer.GetComponent<BattlefieldPreview>() ?? designer.gameObject.AddComponent<BattlefieldPreview>();
        preview.Bind(ViewModel, Panorama);
    }
}
