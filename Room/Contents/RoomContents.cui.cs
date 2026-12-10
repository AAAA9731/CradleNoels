using System.Collections.ObjectModel;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Title;
using nel;

namespace CradleNoels.Room.Contents;

internal partial class ROOMCONTENTS
{
    UiBoxDesigner ICUI.GetUIWindow(UiBoxDesignerFamily source) => TitleFlow.PrepareEditorWindow(GetUIWindow(source));
}

internal sealed class RoomContentsViewModel : CuiViewModel
{
    private ObservableCollection<RoomConfigEntry> entries = [];
    // Read-only view for guests: plugins, skills and magic list what is switched off, without quantities.
    internal static RoomContentsViewModel For(RoomCategory category, ObservableCollection<RoomConfigEntry> entries) => new()
    {
        Title = category.Title(),
        Entries = entries,
        ShowQuantity = !category.IsToggle() && category != RoomCategory.Weather,
        Heading = category.IsToggle() ? CradleNoelsText.cradlenoels_room_disabled : CradleNoelsText.cradlenoels_room_selected
    };

    public string Title { get; internal set; } = "";
    public string Heading { get; internal set; } = CradleNoelsText.cradlenoels_room_selected;
    public bool ShowQuantity { get; internal set; } = true;
    public ObservableCollection<RoomConfigEntry> Entries { get => entries; internal set => Set(ref entries, value); }
    public CuiCommand BackCommand { get; } = new(TitleFlow.RequestRoomReturn);
}
