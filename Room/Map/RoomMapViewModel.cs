using System;
using System.Collections.Generic;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Title;

namespace CradleNoels.Room.Map;

internal sealed class RoomMapViewModel : CuiViewModel, IBattlefieldPreview
{
    private const int PageSize = 4;
    private readonly RoomBattlefield[] catalog;
    private RoomBattlefield[] results;
    private int page;
    private string search = "";

    public RoomMapViewModel() : this(null, Array.Empty<RoomBattlefield>(), _ => { }) { }

    internal RoomMapViewModel(RoomBattlefield saved, IReadOnlyList<RoomBattlefield> areas, Action<RoomBattlefield> use)
    {
        catalog = areas.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(a => a.MapKey, StringComparer.Ordinal).ToArray();
        results = catalog;
        BackCommand = new CuiCommand(TitleFlow.RequestRoomReturn);
        PreviewCommand = new CuiCommand<RoomBattlefield>(Select);
        PreviousCommand = new CuiCommand(() => SetPage(page - 1), () => page > 0);
        NextCommand = new CuiCommand(() => SetPage(page + 1), () => (page + 1) * PageSize < results.Length);
        UseCommand = new CuiCommand(() =>
        {
            use(Selected);
            TitleFlow.RequestRoomReturn();
        }, () => Selected != null);

        int index = saved == null ? -1 : Array.FindIndex(catalog, a =>
            a.MapKey == saved.MapKey && a.Layer == saved.Layer && a.Label == saved.Label && a.Bounds == saved.Bounds);
        SetPage(Math.Max(0, index) / PageSize, index < 0 ? null : catalog[index]);
    }

    public string Search
    {
        get => search;
        set
        {
            if (!Set(ref search, value ?? "")) return;
            string query = search.Trim();
            bool Matches(string s) => s.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
            results = catalog.Where(a => Matches(a.Name) || Matches(a.Location) || Matches(a.MapKey) || Matches(a.Label)).ToArray();
            SetPage(0);
        }
    }

    public IReadOnlyList<RoomBattlefield> PageRows { get; private set; }
    public string PageLabel => results.Length == 0 ? "0 / 0" : $"{page + 1} / {(results.Length + PageSize - 1) / PageSize}";
    public RoomBattlefield Selected { get; private set; }
    public string SelectedName => Selected?.Name ?? CradleNoelsText.cradlenoels_room_no_results;
    public string SelectedLocation => Selected?.Location ?? "";
    public CuiCommand BackCommand { get; }
    public CuiCommand PreviousCommand { get; }
    public CuiCommand NextCommand { get; }
    public CuiCommand<RoomBattlefield> PreviewCommand { get; }
    public CuiCommand UseCommand { get; }
    public event Action PreviewChanged;

    private void SetPage(int index, RoomBattlefield selected = null)
    {
        page = index;
        PageRows = results.Skip(index * PageSize).Take(PageSize).ToArray();
        Select(selected ?? PageRows.FirstOrDefault());
        OnPropertyChanged(nameof(PageRows));
        OnPropertyChanged(nameof(PageLabel));
        PreviousCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
    }

    private void Select(RoomBattlefield area)
    {
        if (Selected == area) return;
        Selected = area;
        OnPropertyChanged(nameof(SelectedName));
        OnPropertyChanged(nameof(SelectedLocation));
        UseCommand.RaiseCanExecuteChanged();
        PreviewChanged?.Invoke();
    }
}
