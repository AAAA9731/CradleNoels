using System.Collections.Generic;
using System.Linq;
using CradleLoader.UI;
using CradleNoels.Localization;

namespace CradleNoels.Battle;

/// <summary>The values of the settlement page. The scores are final when the page opens; only the ready state changes afterwards.</summary>
internal sealed class ResultViewModel : CuiViewModel
{
    private RoomSession room;
    private string readyText = " ", actionLabel = " ";
    private bool canConfirm;

    // The generated window makes the view model itself, so the room is handed over afterwards.
    public ResultViewModel() => ConfirmCommand = new CuiCommand(() => room.ConfirmResult(), () => canConfirm);

    /// <summary>Takes the finished scores from the room. Call before the window is built.</summary>
    internal void Load(RoomSession room)
    {
        this.room = room;

        var rounds = (room.SeriesEnds ? room.History : room.History.Where(r => r.Index == room.RoundIndex)).ToList();
        var totals = room.SeriesEnds ? RoundScore.Totals(rounds).ToList() : null;
        var latest = rounds.LastOrDefault();
        Progress = $"{room.Room.Settings.MainModeLabel}    ◇    {room.RoundIndex + 1:D2} / {room.Room.Settings.RoundCount:D2}";
        Title = totals != null || latest == null ? CradleNoelsText.cradlenoels_result : Outcome(latest);
        MapName = latest?.Map ?? " ";

        foreach (var round in rounds)
        {
            if (totals != null) Rows.Add(ResultRow.ForSection($"{round.Index + 1:D2}   {round.Map}", Outcome(round)));
            AddTable(round.Players.Values.OrderBy(p => p.Id), totals == null && round.Index == room.RoundIndex);
        }
        if (totals != null)
        {
            Rows.Add(ResultRow.ForSection(CradleNoelsText.cradlenoels_totals, " "));
            AddTable(totals, true);
        }
    }

    public CuiCommand ConfirmCommand { get; }
    public string Progress { get; private set; } = " ";
    public string Title { get; private set; } = " ";
    public string MapName { get; private set; } = " ";
    public List<ResultRow> Rows { get; } = new();
    public string ReadyText { get => readyText; private set => Set(ref readyText, value); }
    public string ActionLabel { get => actionLabel; private set => Set(ref actionLabel, value); }

    /// <summary>Called every frame; only changed values reach the window.</summary>
    internal void Refresh(bool open, bool closing)
    {
        // Everyone has confirmed once the page closes, even those whose confirmation did not arrive here yet.
        int ready = closing ? room.Room.Players.Count : room.ReadyCount;
        ReadyText = $"{CradleNoelsText.cradlenoels_room_ready}     {ready} / {room.Room.Players.Count}";
        ActionLabel = closing || room.Confirmed ? CradleNoelsText.cradlenoels_resultwait
            : room.SeriesEnds ? CradleNoelsText.cradlenoels_backroom : CradleNoelsText.cradlenoels_room_ready;
        bool confirmable = open && !closing && !room.Confirmed;
        if (confirmable != canConfirm)
        {
            canConfirm = confirmable;
            ConfirmCommand.RaiseCanExecuteChanged();
        }
        foreach (var row in Rows)
            if (row.ShowReady)
                row.Mark = (closing ? room.Room.Players.Any(member => member.Id == row.PlayerId) : room.IsResultReady(row.PlayerId))
                    ? RoomPlayer.ReadyMark : " ";
    }

    private void AddTable(IEnumerable<PlayerScore> players, bool showReady)
    {
        var settings = room.Room.Settings;
        Rows.Add(ResultRow.ForColumns(settings.HasPlayerCombat, settings.UsesEnemies));
        foreach (var p in players)
        {
            string side = settings.UsesFactions && p.Side > 0 ? $"[{RoundScore.SideLabel(p.Side)}]   " : "";
            Rows.Add(new ResultRow
            {
                IsPlayer = true,
                PlayerId = p.Id,
                ShowReady = showReady,
                IsLocal = p.Id == room.Room.LocalPlayer.Id,
                IsOther = p.Id != room.Room.LocalPlayer.Id,
                Name = side + p.DisplayName,
                ShowKda = settings.HasPlayerCombat,
                Kda = $"{p.Kills}  /  {p.Deaths}  /  {p.Assists}",
                ShowMonsters = settings.UsesEnemies,
                Monsters = p.Monsters.ToString()
            });
        }
    }

    private string Outcome(RoundScore round) => ChatLine.Outcome(round, room.Room.Settings.FreeForAll).Display;
}

/// <summary>One line of the score list: a section title, the column titles of a table, or a player.</summary>
internal sealed class ResultRow : CuiViewModel
{
    private string mark = " ";

    internal int PlayerId;
    internal bool ShowReady;
    public bool IsSection { get; private set; }
    public bool IsColumns { get; private set; }
    public bool IsPlayer { get; internal set; }
    public bool IsLocal { get; internal set; }
    public bool IsOther { get; internal set; }
    public bool ShowKda { get; internal set; }
    public bool ShowMonsters { get; internal set; }
    public bool ShowKdaHeading { get; private set; }
    public bool ShowMonstersHeading { get; private set; }
    public string Section { get; private set; } = " ";
    public string Outcome { get; private set; } = " ";
    public string Name { get; internal set; } = " ";
    public string Kda { get; internal set; } = " ";
    public string Monsters { get; internal set; } = " ";
    public string Mark { get => mark; internal set => Set(ref mark, value); }

    internal static ResultRow ForSection(string title, string outcome) => new() { IsSection = true, Section = title, Outcome = outcome };

    internal static ResultRow ForColumns(bool kda, bool monsters) =>
        new() { IsColumns = true, ShowKdaHeading = kda, ShowMonstersHeading = monsters };
}
