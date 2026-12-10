using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CradleLoader;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Title;

namespace CradleNoels.Room.Contents;

internal sealed class RoomEntriesViewModel : CuiViewModel
{
    private const int PageSize = 4;
    private readonly IReadOnlyList<RoomCatalogEntry> catalog;
    private RoomCatalogEntry[] filtered = Array.Empty<RoomCatalogEntry>();
    private string search = "";
    private RoomEntryKind? kindFilter;
    private int page;
    private readonly RoomCategory category;

    // CUI constructs a default view model before the title supplies the live catalog.
    public RoomEntriesViewModel() : this([], RoomCategory.Items, Array.Empty<RoomCatalogEntry>()) { }

    internal RoomEntriesViewModel(ObservableCollection<RoomConfigEntry> entries, RoomCategory category)
        : this(entries, category, RoomCatalog.Read(category)) { }

    internal RoomEntriesViewModel(ObservableCollection<RoomConfigEntry> entries, RoomCategory category, IReadOnlyList<RoomCatalogEntry> catalog)
    {
        Entries = entries;
        this.category = category;
        this.catalog = catalog;
        BackCommand = new CuiCommand(TitleFlow.RequestRoomReturn);
        FilterKindCommand = new CuiCommand(() =>
        {
            kindFilter = kindFilter switch { null => RoomEntryKind.Equipment, RoomEntryKind.Equipment => RoomEntryKind.Item, _ => null };
            OnPropertyChanged(nameof(FilterLabel));
            Filter();
        });
        SelectCommand = new CuiCommand<RoomCatalogEntry>(Select);
        AddCommand = new CuiCommand(Add, () => Selected != null);
        RemoveCommand = new CuiCommand<RoomConfigEntry>(entry => { Entries.Remove(entry); RefreshSelectedState(); });
        DisableAllCommand = new CuiCommand(DisableAll);
        EnableAllCommand = new CuiCommand(() => { Entries.Clear(); RefreshSelectedState(); });
        EnableCommand = new CuiCommand(() =>
        {
            var disabled = Selected == null ? null : Find(Selected);
            if (disabled != null) Entries.Remove(disabled);
            RefreshSelectedState();
        }, () => Selected != null);
        PrevCommand = new CuiCommand(() => SetPage(page - 1), () => page > 0);
        NextCommand = new CuiCommand(() => SetPage(page + 1), () => (page + 1) * PageSize < filtered.Length);
        Filter();
    }

    public ObservableCollection<RoomConfigEntry> Entries { get; }
    public IReadOnlyList<RoomCatalogEntry> PageRows { get; private set; }
    public string Search
    {
        get => search;
        set { if (Set(ref search, value ?? "")) Filter(); }
    }
    public string Title => category.Title();
    // Plugins, skills and magic list what is switched off, so they have no quantity.
    public bool IsToggle => category.IsToggle();
    public bool ShowQuantity => !IsToggle && category != RoomCategory.Weather;
    public bool ShowRemove => !IsToggle;
    public string AddLabel => IsToggle ? CradleNoelsText.cradlenoels_room_disable : CradleNoelsText.cradlenoels_room_add;
    // The highlighted entry gets Disable or Enable depending on whether it is already in the disabled list.
    public bool ShowEnable => IsToggle && Selected != null && Find(Selected) != null;
    public bool ShowAdd => !ShowEnable;
    public string SelectedHeading => IsToggle ? CradleNoelsText.cradlenoels_room_disabled : CradleNoelsText.cradlenoels_room_selected;
    public string PageLabel => filtered.Length == 0 ? "0 / 0" : $"{page + 1} / {(filtered.Length + PageSize - 1) / PageSize}";
    public RoomCatalogEntry Selected { get; private set; }
    public string SelectedName => Selected?.Name ?? CradleNoelsText.cradlenoels_room_no_results;
    public string SelectedDetail => Selected?.Detail ?? "";
    internal event Action SelectionChanged;
    public bool ShowKindFilter => category == RoomCategory.Items;
    public string FilterLabel => kindFilter switch
    {
        RoomEntryKind.Equipment => CradleNoelsText.cradlenoels_room_equipment,
        RoomEntryKind.Item => CradleNoelsText.cradlenoels_room_item,
        _ => CradleNoelsText.cradlenoels_room_all,
    };
    public CuiCommand FilterKindCommand { get; }
    public CuiCommand BackCommand { get; }
    public CuiCommand<RoomCatalogEntry> SelectCommand { get; }
    public CuiCommand AddCommand { get; }
    public CuiCommand EnableCommand { get; }
    public CuiCommand DisableAllCommand { get; }
    public CuiCommand EnableAllCommand { get; }
    public CuiCommand<RoomConfigEntry> RemoveCommand { get; }
    public CuiCommand PrevCommand { get; }
    public CuiCommand NextCommand { get; }

    private void Filter()
    {
        string query = search.Trim();
        filtered = catalog.Where(row => !kindFilter.HasValue || row.Kind == kindFilter)
            .Where(row => row.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
            row.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            row.AddonId?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        SetPage(0);
    }

    private void SetPage(int index)
    {
        page = index;
        PageRows = filtered.Skip(page * PageSize).Take(PageSize).ToArray();
        Select(PageRows.FirstOrDefault());
        OnPropertyChanged(nameof(PageRows));
        OnPropertyChanged(nameof(PageLabel));
        PrevCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
    }

    private void Select(RoomCatalogEntry row)
    {
        if (Selected == row) return;
        Selected = row;
        OnPropertyChanged(nameof(SelectedName));
        OnPropertyChanged(nameof(SelectedDetail));
        AddCommand.RaiseCanExecuteChanged();
        EnableCommand.RaiseCanExecuteChanged();
        RefreshSelectedState();
        SelectionChanged?.Invoke();
    }

    private void RefreshSelectedState()
    {
        OnPropertyChanged(nameof(ShowEnable));
        OnPropertyChanged(nameof(ShowAdd));
    }

    private RoomConfigEntry Find(RoomCatalogEntry row) =>
        Entries.FirstOrDefault(entry => entry.Key == row.Key && entry.Kind == row.Kind);

    private void Add()
    {
        var existing = Find(Selected);
        if (existing == null)
        {
            if (category == RoomCategory.Weather)
            {
                var added = System.Enum.Parse<nel.WeatherItem.WEATHER>(Selected.Key);
                foreach (var other in Entries.Where(e => MapWeather.Conflict(added, System.Enum.Parse<nel.WeatherItem.WEATHER>(e.Key))).ToArray()) Entries.Remove(other);
            }
            Entries.Add(new RoomConfigEntry(Selected));
        }
        else if (ShowQuantity && existing.Quantity < int.MaxValue) existing.Quantity++;
        RefreshSelectedState();
    }

    // Disables everything the search and filter currently match.
    private void DisableAll()
    {
        foreach (var row in filtered)
            if (Find(row) == null) Entries.Add(new RoomConfigEntry(row));
        RefreshSelectedState();
    }
}
