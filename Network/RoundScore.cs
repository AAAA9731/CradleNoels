using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

internal sealed class PlayerScore
{
    internal int Id, Side, Kills, Deaths, Assists, Monsters;
    internal string Name;
    internal string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"#{Id}" : Name.Trim();
    internal PlayerScore Copy() => (PlayerScore)MemberwiseClone();
}

internal sealed class RoundScore
{
    internal const int Cleared = -1, Failed = -2, TimedOut = -3;
    internal int Index, Winner;
    internal string Map;
    internal string MapKey; // Local map identifier for diagnostics.
    internal readonly Dictionary<int, PlayerScore> Players = new();
    private readonly Dictionary<int, Dictionary<int, int>> hits = new();
    private readonly Dictionary<int, int> fatal = new();
    private readonly HashSet<int> eliminated = new();

    internal string PlayerName(int id) => Players.TryGetValue(id, out var p) ? p.DisplayName : $"#{id}";
    internal static string SideLabel(int side) => side is >= 1 and <= 26 ? ((char)('A' + side - 1)).ToString() : side.ToString();

    internal void Hit(int victim, int source, int tick, bool lethal)
    {
        if (eliminated.Contains(victim) || !Players.TryGetValue(victim, out var target) ||
            !Players.TryGetValue(source, out var attacker) || target.Side == attacker.Side) return;
        if (!hits.TryGetValue(victim, out var by)) hits[victim] = by = new();
        by[source] = tick;
        if (lethal) fatal[victim] = source;
    }

    internal void Revive(int victim) { hits.Remove(victim); fatal.Remove(victim); }
    internal void Down(int victim, int tick)
    {
        if (!hits.TryGetValue(victim, out var by)) return;
        foreach (int id in by.Where(p => tick - p.Value > 10 * MatchClock.Hz).Select(p => p.Key).ToArray()) by.Remove(id);
    }

    internal bool Eliminate(int victim, out int killer)
    {
        killer = -1;
        if (!Players.TryGetValue(victim, out var target) || !eliminated.Add(victim)) return false;
        target.Deaths++;
        if (fatal.TryGetValue(victim, out int source))
        {
            killer = source;
            Players[killer].Kills++;
            if (hits.TryGetValue(victim, out var by))
                foreach (int id in by.Keys) if (id != killer && Players[id].Side == Players[killer].Side) Players[id].Assists++;
        }
        Revive(victim);
        return true;
    }

    internal void Write(NetDataWriter w)
    {
        w.Put(Index); w.Put(Winner); w.Put(Map ?? ""); w.Put(Players.Count);
        foreach (var s in Players.Values)
        {
            w.Put(s.Id); w.Put(s.Side); w.Put(s.Name ?? ""); w.Put(s.Kills); w.Put(s.Deaths); w.Put(s.Assists); w.Put(s.Monsters);
        }
    }

    internal static RoundScore Read(NetDataReader r)
    {
        var round = new RoundScore { Index = r.GetInt(), Winner = r.GetInt(), Map = r.GetString(256) };
        int count = r.GetInt();
        if (count < 0 || count > r.AvailableBytes / 26) throw new InvalidDataException("Invalid score table.");
        for (int i = 0; i < count; i++)
        {
            var s = new PlayerScore { Id = r.GetInt(), Side = r.GetInt(), Name = r.GetString(64), Kills = r.GetInt(),
                Deaths = r.GetInt(), Assists = r.GetInt(), Monsters = r.GetInt() };
            if (s.Kills < 0 || s.Deaths < 0 || s.Assists < 0 || s.Monsters < 0 || !round.Players.TryAdd(s.Id, s))
                throw new InvalidDataException("Invalid player score.");
        }
        return round;
    }

    internal static IEnumerable<PlayerScore> Totals(IEnumerable<RoundScore> rounds)
    {
        var totals = new SortedDictionary<int, PlayerScore>();
        foreach (var round in rounds)
            foreach (var s in round.Players.Values)
                if (!totals.TryGetValue(s.Id, out var t)) totals[s.Id] = s.Copy();
                else { t.Kills += s.Kills; t.Deaths += s.Deaths; t.Assists += s.Assists; t.Monsters += s.Monsters; }
        return totals.Values;
    }
}
