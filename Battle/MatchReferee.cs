using System;
using System.Collections.Generic;
using System.Linq;

namespace CradleNoels.Battle;

internal enum LifeState : byte { Alive, Down, Out }

// All distances and deadlines are checked on the host. A ticket belongs to one helper and one attempt.
internal sealed class MatchReferee
{
    internal sealed class Fighter
    {
        internal int Id, Faction, Deadline, Ticket, Helper = -1;
        internal LifeState State;
    }

    internal readonly Dictionary<int, Fighter> Fighters = new();
    internal Action<Fighter> Changed;
    internal Action<int> Finished;
    internal Func<int, int, bool> Nearby;
    private int nextTicket;
    private bool finished;

    internal void Down(int id, int tick)
    {
        if (finished || !Fighters.TryGetValue(id, out var f) || f.State != LifeState.Alive) return;
        f.State = LifeState.Down;
        f.Deadline = tick + 10 * MatchClock.Hz;
        Changed(f);
    }

    internal void Step(int tick, bool competingSides = true)
    {
        if (finished) return;
        foreach (var f in Fighters.Values)
        {
            if (f.State != LifeState.Down) continue;
            bool standingAlly = Fighters.Values.Any(p => p.Faction == f.Faction && p.State == LifeState.Alive);
            if (tick >= f.Deadline || !standingAlly)
            {
                f.State = LifeState.Out;
                Assign(f, -1);
                continue;
            }
            if (f.Helper >= 0 && Eligible(f, f.Helper)) continue;
            var helper = Fighters.Values.FirstOrDefault(p => Eligible(f, p.Id) && !Fighters.Values.Any(other => other.Helper == p.Id));
            if (f.Helper != (helper?.Id ?? -1)) Assign(f, helper?.Id ?? -1);
        }
        var sides = Fighters.Values.Where(f => f.State == LifeState.Alive).Select(f => f.Faction).Distinct().Take(2).ToArray();
        if (sides.Length > 1 || (!competingSides && sides.Length > 0)) return;
        finished = true;
        Finished(sides.Length == 0 ? 0 : sides[0]);
    }

    private bool Eligible(Fighter f, int helper) => Fighters.TryGetValue(helper, out var h) &&
        h.State == LifeState.Alive && h.Faction == f.Faction && Nearby(h.Id, f.Id);

    private void Assign(Fighter f, int helper)
    {
        f.Helper = helper;
        f.Ticket = ++nextTicket;
        Changed(f);
    }

    internal bool Complete(int helper, int target, int ticket, int tick)
    {
        if (finished || !Fighters.TryGetValue(target, out var f) || f.State != LifeState.Down || tick >= f.Deadline ||
            f.Helper != helper || f.Ticket != ticket || !Eligible(f, helper)) return false;
        f.State = LifeState.Alive;
        f.Deadline = 0;
        Assign(f, -1);
        return true;
    }
}
