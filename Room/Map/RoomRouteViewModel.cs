using System;
using System.Collections.Generic;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Localization;
using CradleNoels.Title;

namespace CradleNoels.Room.Map;

internal sealed class RoundNode : CuiViewModel
{
    private bool selected;
    internal RoundNode(int index, bool hasNext) { Index = index; HasNext = hasNext; }
    internal int Index { get; }
    public bool HasNext { get; }
    public bool Selected { get => selected; internal set => Set(ref selected, value); }
    public string Number => (Index + 1).ToString();
}

internal sealed class RoomRouteViewModel : CuiViewModel, IBattlefieldPreview
{
    private const int PageSize = 5;
    private readonly RoomMatchSettings settings;
    private readonly IReadOnlyDictionary<string, string> names;
    private RoomRotation rotation;
    private BattleRound round;
    private int index;

    public RoomRouteViewModel() : this(new RoomMatchSettings(), [], []) { }

    internal RoomRouteViewModel(RoomMatchSettings settings, IReadOnlyList<RoomBattlefield> areas,
        IReadOnlyList<RoomCatalogEntry> enemies) : this(settings, areas, enemies, true) { }

    internal RoomRouteViewModel(RoomMatchSettings settings, IReadOnlyList<RoomBattlefield> areas,
        IReadOnlyList<RoomCatalogEntry> enemies, bool canEdit)
    {
        CanEdit = canEdit;
        this.settings = settings;
        Areas = areas;
        names = enemies.ToDictionary(e => e.Key, e => e.Name);
        BackCommand = new CuiCommand(TitleFlow.RequestRoomReturn);
        SelectCommand = new CuiCommand<RoundNode>(node => Select(node.Index));
        PreviousCommand = new CuiCommand(() => Select(index - 1), () => index > 0);
        NextCommand = new CuiCommand(() => Select(index + 1), () => index < Count - 1);
        AddCommand = new CuiCommand(() => TitleFlow.RequestRoundMap(true), () => EditCustom);
        AddBossCommand = new CuiCommand(() => TitleFlow.RequestRoundMap(true, boss: true), () => EditBoss);
        ToggleBossCommand = new CuiCommand(() =>
        {
            settings.BossRounds = !settings.BossRounds;
            ReloadAt(Math.Min(index, Count - 1));
            OnPropertyChanged(nameof(BossToggleLabel));
            OnPropertyChanged(nameof(DefaultStages));
        }, () => CanEdit && ShowBossToggle);
        MapCommand = new CuiCommand(() => TitleFlow.RequestRoundMap(false, Slot.Battlefield.IsBoss && settings.UsesEnemies), () => CanEdit && Slot != null);
        EnemiesCommand = new CuiCommand(TitleFlow.RequestEnemies, () => CustomEnemies && Slot != null && !Slot.Encounter.UseNative);
        WeatherCommand = new CuiCommand(TitleFlow.RequestWeather, () => Slot != null);
        ToggleEnemiesCommand = new CuiCommand(() =>
        {
            Slot.Encounter.UseNative = !Slot.Encounter.UseNative;
            Refresh();
        }, () => EditCustomEnemies && Slot?.Battlefield.Grade > 0);
        MoveLeftCommand = new CuiCommand(() => Move(-1), () => CanEdit && Slot != null && index > 0);
        MoveRightCommand = new CuiCommand(() => Move(1), () => CanEdit && Slot != null && index < Count - 1);
        RemoveCommand = new CuiCommand(() =>
        {
            settings.Sequence.RemoveAt(index);
            ReloadAt(Math.Max(0, Math.Min(index, Count - 1)));
        }, () => CanEdit && Slot != null);
        if (areas.Count > 0)
        {
            rotation = settings.PreviewRotation(areas);
            Select(0);
        }
    }

    internal IReadOnlyList<RoomBattlefield> Areas { get; }
    internal RoomRoundSlot Slot => IsCustom && Count > 0 ? settings.Sequence[index] : null;
    private int Count => settings.RoundCount;
    public bool CanEdit { get; }
    public bool EditCustom => CanEdit && IsCustom;
    public bool EditBoss => EditCustom && settings.UsesEnemies;
    public bool ViewCustom => !CanEdit && IsCustom;
    public bool CustomEnemies => IsCustom && settings.UsesEnemies && Slot?.Battlefield.IsBoss != true;
    public bool BossRound => round?.IsBoss == true;
    public bool EditCustomEnemies => CanEdit && CustomEnemies;
    public bool ViewCustomEnemies => !CanEdit && CustomEnemies;
    public bool DefaultEnemies => IsDefault && settings.UsesEnemies;
    public bool RandomEnemies => IsRandom && settings.UsesEnemies;
    public bool EditRandom => CanEdit && IsRandom;
    public bool ViewRandom => !CanEdit && IsRandom;
    public string StrengthRange => $"{Minimum} – {Maximum}";
    public bool IsCustom => settings.IsCustom;
    public bool IsDefault => settings.Mode == RotationMode.Default;
    public bool IsRandom => settings.Mode == RotationMode.Random;
    public bool IsSimulation => settings.IsSimulation;
    public string Title => settings.ModeLabel;
    public IReadOnlyList<RoundNode> Nodes { get; private set; } = Array.Empty<RoundNode>();
    public string Position => Count == 0 ? "0 / 0" : $"{index + 1} / {Count}";
    public RoomBattlefield Selected => IsSimulation ? null : round?.Map;
    public string MapName => IsSimulation ? CradleNoelsText.cradlenoels_sim_name
        : Selected?.Name ?? (CanEdit ? CradleNoelsText.cradlenoels_route_add_hint : CradleNoelsText.cradlenoels_room_map_unset);
    public string Location => Selected == null ? "" : string.Join("  ·  ", new[]
    {
        Selected.Location, Selected.Grade == 0 ? null : $"{CradleNoelsText.cradlenoels_route_grade} {Selected.Grade}"
    }.Where(text => !string.IsNullOrWhiteSpace(text)));
    public bool ShowBossToggle => DefaultEnemies || RandomEnemies;
    public string BossToggleLabel => (settings.BossRounds ? "☑ " : "☐ ") + CradleNoelsText.cradlenoels_route_bossrounds;
    public string DefaultStages => DefaultEnemies && settings.BossRounds ? $"1 → 2 → 3 → 4 → {CradleNoelsText.cradlenoels_route_boss}" : "1 → 2 → 3 → 4";
    public string EnemyMode => Slot?.Encounter.UseNative == false
        ? CradleNoelsText.cradlenoels_route_custom_enemies : CradleNoelsText.cradlenoels_route_native;
    public string EnemySummary
    {
        get
        {
            if (round == null || IsSimulation) return "";
            if (round.Enemies == null) return string.Join(" · ", round.Map.EnemyKeys
                .Where(names.ContainsKey).Select(key => names[key]).Distinct());
            if (round.Enemies.Count == 0) return CradleNoelsText.cradlenoels_route_no_enemies;
            return string.Join(" · ", round.Enemies.Select(pair =>
                (names.TryGetValue(pair.Key, out var name) ? name : pair.Key) + (pair.Value > 1 ? $" ×{pair.Value}" : "")));
        }
    }

    public int Minimum
    {
        get => settings.MinStrength;
        set
        {
            if (!CanEdit || value == Minimum) return;
            settings.MinStrength = value;
            OnPropertyChanged(nameof(Minimum));
            OnPropertyChanged(nameof(Maximum));
            Refresh();
        }
    }
    public int Maximum
    {
        get => settings.MaxStrength;
        set
        {
            if (!CanEdit || value == Maximum) return;
            settings.MaxStrength = value;
            OnPropertyChanged(nameof(Minimum));
            OnPropertyChanged(nameof(Maximum));
            Refresh();
        }
    }
    public int Randomness
    {
        get => settings.Randomness;
        set
        {
            if (!CanEdit || Randomness == value) return;
            settings.Randomness = value;
            OnPropertyChanged(nameof(Randomness));
            OnPropertyChanged(nameof(VariationLabel));
            Refresh();
        }
    }
    public string VariationLabel => $"{CradleNoelsText.cradlenoels_route_variation}  {Randomness}%";
    public event Action PreviewChanged;
    public CuiCommand BackCommand { get; }
    public CuiCommand<RoundNode> SelectCommand { get; }
    public CuiCommand PreviousCommand { get; }
    public CuiCommand NextCommand { get; }
    public CuiCommand AddCommand { get; }
    public CuiCommand AddBossCommand { get; }
    public CuiCommand ToggleBossCommand { get; }
    public CuiCommand MapCommand { get; }
    public CuiCommand ToggleEnemiesCommand { get; }
    public CuiCommand EnemiesCommand { get; }
    public CuiCommand WeatherCommand { get; }
    public string WeatherSummary => Slot == null ? "" : Slot.Encounter.Weather.Count == 0 ? XX.TX.Get("Weather_normal") : string.Join(" · ", Slot.Encounter.Weather.Select(e => e.Name));
    public CuiCommand MoveLeftCommand { get; }
    public CuiCommand MoveRightCommand { get; }
    public CuiCommand RemoveCommand { get; }

    internal void ApplyMap(RoomBattlefield map, bool append)
    {
        if (!CanEdit || !IsCustom) return;
        if (append)
        {
            settings.Sequence.Add(new RoomRoundSlot(map));
            ReloadAt(Count - 1);
        }
        else
        {
            Slot.SelectMap(map);
            Refresh();
        }
    }

    private void Move(int offset)
    {
        settings.Sequence.Move(index, index + offset);
        ReloadAt(index + offset);
    }

    private void Select(int position)
    {
        index = position;
        int start = (index / PageSize) * PageSize;
        int visible = Math.Min(PageSize, Count - start);
        if (Nodes.Count != visible || (visible > 0 && Nodes[0].Index != start))
        {
            Nodes = Enumerable.Range(start, visible).Select(i => new RoundNode(i, i < start + visible - 1)).ToArray();
            OnPropertyChanged(nameof(Nodes));
        }
        foreach (var node in Nodes) node.Selected = node.Index == index;
        OnPropertyChanged(nameof(Position));
        PreviousCommand.RaiseCanExecuteChanged();
        NextCommand.RaiseCanExecuteChanged();
        MoveLeftCommand.RaiseCanExecuteChanged();
        MoveRightCommand.RaiseCanExecuteChanged();
        MapCommand.RaiseCanExecuteChanged();
        RemoveCommand.RaiseCanExecuteChanged();
        Preview();
    }

    private void ReloadAt(int position)
    {
        rotation = settings.PreviewRotation(Areas);
        Select(position);
    }

    internal void ReceiveSettings()
    {
        ReloadAt(Math.Min(index, Math.Max(0, Count - 1)));
        OnPropertyChanged(string.Empty);
    }

    internal void Refresh()
    {
        rotation = settings.PreviewRotation(Areas);
        Preview();
    }

    private void Preview()
    {
        round = Count > 0 && Areas.Count > 0 ? rotation.RoundAt(index) : null;
        OnPropertyChanged(nameof(MapName));
        OnPropertyChanged(nameof(Location));
        OnPropertyChanged(nameof(EnemyMode));
        OnPropertyChanged(nameof(EnemySummary));
        OnPropertyChanged(nameof(CustomEnemies));
        OnPropertyChanged(nameof(EditCustomEnemies));
        OnPropertyChanged(nameof(ViewCustomEnemies));
        OnPropertyChanged(nameof(BossRound));
        OnPropertyChanged(nameof(WeatherSummary));
        WeatherCommand.RaiseCanExecuteChanged();
        EnemiesCommand.RaiseCanExecuteChanged();
        ToggleEnemiesCommand.RaiseCanExecuteChanged();
        PreviewChanged?.Invoke();
    }
}
