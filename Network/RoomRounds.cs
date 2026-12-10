using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LiteNetLib;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

internal sealed partial class RoomSession
{
    internal int RoundIndex { get; private set; }
    internal bool LastRound => RoundIndex + 1 >= Room.Settings.RoundCount;
    // A simulation has no series: after each battle everyone returns to the simulation lobby.
    internal bool SeriesEnds => LastRound && !Room.Settings.IsSimulation;
    internal readonly List<RoundScore> History = new();
    internal RoundScore CurrentScore { get; private set; }
    internal bool Sealed { get; private set; }
    internal bool Confirmed { get; private set; }
    internal event Action RoundTransition;
    private int epoch;
    private readonly Dictionary<int, int> monsterCredits = new();
    private bool sentFinalCount;
    private readonly HashSet<int> confirmed = new();
    internal bool IsResultReady(int id) => confirmed.Contains(id) || (Confirmed && id == Room.LocalPlayer.Id);
    internal int ReadyCount => Room.Players.Count(p => IsResultReady(p.Id));
    private void MarkRoundReady(int id)
    {
        if (!confirmed.Add(id)) return;
        LogRoom($"Player #{id} confirmed the round result. Ready: {ReadyCount}/{Room.Players.Count}.");
        if (host == null) return;
        writer.Reset(); MatchHeader(writer, RoomMessage.Continue); writer.Put(id);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void StartSeries()
    {
        RoundIndex = 0;
        History.Clear();
        Room.MarkStarted();
        LogRoom($"Match started. Mode: {Room.Settings.MainMode}, rounds: {Room.Settings.RoundCount}, players: {Room.Players.Count}.");
        foreach (var p in Room.Players)
            LogRoom($"Roster: player #{p.Id} {p.Nickname}, faction {p.Faction}.");
        ResetRound();
    }

    private void ResetRound()
    {
        epoch++;
        cleared.Clear();
        encoder.Reset(); decoders.Clear(); loaded.Clear(); pendingResult.Clear(); confirmed.Clear();
        Sealed = Confirmed = sentFinalCount = false; ResultFrame = 0; monsterCredits.Clear();
        CurrentScore = new RoundScore { Index = RoundIndex };
        foreach (var p in Room.Players)
            CurrentScore.Players[p.Id] = new PlayerScore { Id = p.Id, Side = p.Faction, Name = p.Nickname };
        Room.SimLobby = SimLobby;
    }

    private void MatchHeader(NetDataWriter w, RoomMessage kind) { w.Put((byte)kind); w.Put(epoch); }

    internal void AppliedHit(int source, bool lethal)
    {
        if (!Room.Started || Room.Settings.MainMode == GameMode.PvE) return;
        if (host != null) CurrentScore.Hit(Room.LocalPlayer.Id, source, MatchClock.Frame, lethal);
        else
        {
            writer.Reset(); MatchHeader(writer, RoomMessage.AppliedHit); writer.Put(source); writer.Put(lethal);
            server.Send(writer, DeliveryMethod.ReliableOrdered);
        }
    }

    internal void MonsterDefeated(int killer)
    {
        if (!Room.Started || !Room.Settings.UsesEnemies || sentFinalCount || !CurrentScore.Players.ContainsKey(killer)) return;
        monsterCredits.TryGetValue(killer, out int n);
        monsterCredits[killer] = n + 1;
    }

    private void ReadCredits(NetDataReader r, bool apply)
    {
        int count = r.GetInt();
        if (count < 0 || count > CurrentScore.Players.Count || count * 8 != r.AvailableBytes) throw new InvalidDataException();
        for (int i = 0; i < count; i++)
        {
            int id = r.GetInt(), kills = r.GetInt();
            if (!CurrentScore.Players.TryGetValue(id, out var score) || kills < 0 || kills > 1000000) throw new InvalidDataException();
            if (apply) score.Monsters += kills;
        }
    }

    internal void ConfirmResult()
    {
        if (End != RoomEnd.None || !Sealed || Confirmed || History.Count <= RoundIndex) return;
        Confirmed = true;
        if (host != null) MarkRoundReady(Room.LocalPlayer.Id);
        else
        {
            writer.Reset(); MatchHeader(writer, RoomMessage.Continue);
            server.Send(writer, DeliveryMethod.ReliableOrdered);
        }
    }

    private void PollRound()
    {
        if (!Sealed || !Room.Started) return;
        if (!sentFinalCount && MatchClock.Frame >= ResultFrame)
        {
            sentFinalCount = true;
            if (host == null)
            {
                writer.Reset(); MatchHeader(writer, RoomMessage.ResultAck); writer.Put(monsterCredits.Count);
                foreach (var credit in monsterCredits) { writer.Put(credit.Key); writer.Put(credit.Value); }
                server.Send(writer, DeliveryMethod.ReliableOrdered);
            }
            else foreach (var credit in monsterCredits) CurrentScore.Players[credit.Key].Monsters += credit.Value;
        }
        if (host == null || !sentFinalCount || !ResultDelivered) return;
        if (History.Count == RoundIndex)
        {
            writer.Reset(); MatchHeader(writer, RoomMessage.Score); CurrentScore.Write(writer);
            foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
            FinishScore(CurrentScore);
        }
        if (!Room.Players.All(p => confirmed.Contains(p.Id))) return;
        writer.Reset(); MatchHeader(writer, RoomMessage.Advance);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        AdvanceRound();
    }

    private void FinishScore(RoundScore score)
    {
        if (!Sealed || score.Index != RoundIndex || History.Count != RoundIndex) return;
        if (!string.IsNullOrEmpty(CurrentScore.Map)) score.Map = CurrentScore.Map;
        History.Add(score);
        Remember(ChatLine.Outcome(score, Room.Settings.FreeForAll));
        foreach (var p in score.Players.Values.OrderBy(p => p.Id))
            LogRoom($"Round score for #{p.Id} {p.DisplayName}: map {CurrentScore.MapKey ?? "unknown"}, K/D/A {p.Kills}/{p.Deaths}/{p.Assists}, monsters defeated {p.Monsters}.");
        ResultReceived?.Invoke(score.Winner);
    }

    /// <summary>Host only, simulation mode: ends the simulation and brings every player back to the room.</summary>
    internal void EndSimulation()
    {
        if (host == null || End != RoomEnd.None || !Room.Started || Sealed || !Room.Settings.IsSimulation) return;
        writer.Reset(); MatchHeader(writer, RoomMessage.SimEnd);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
        LeaveSimulation();
    }

    // Both sides: the match is over and the room is back in its lobby.
    private void LeaveSimulation()
    {
        LogRoom("Simulation ended. Returning to the room.");
        arriving.Clear();
        History.Clear();
        RoundIndex = 0;
        ResetRound();
        Room.MarkStarted(false);
        Room.Settings.Mode = Room.Settings.RouteMode;
        foreach (var p in Room.Players) Room.SetReady(p, p.IsHost);
        rosterDirty = true;
        RoundTransition?.Invoke();
    }

    private void AdvanceRound()
    {
        if (History.Count != RoundIndex + 1 || !Sealed) return;
        if (Room.Settings.IsSimulation)
        {
            // No series: the simulation lobby stays open and the next battle starts from a clean round.
            LogRoom("Returning to the simulation lobby.");
            History.Clear();
            RoundIndex = 0;
            ResetRound();
            RoundTransition?.Invoke();
            return;
        }
        bool last = LastRound;
        LogRoom(last ? "All players confirmed. Returning to the lobby." : "All players are ready. Starting the next round.");
        if (!last) RoundIndex++;
        ResetRound();
        if (last)
        {
            Room.MarkStarted(false);
            foreach (var p in Room.Players) Room.SetReady(p, p.IsHost);
            rosterDirty = true;
        }
        RoundTransition?.Invoke();
    }
}
