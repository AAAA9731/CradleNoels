using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CradleNoels.Localization;
using LiteNetLib;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

internal enum ChatKind : byte { Player, Joined, Left, Started, Notice, Down, Defeated, Out, Rescued, PlayerWon, TeamWon, Cleared, Failed, TimedOut, Draw }

internal sealed class ChatLine
{
    internal ChatKind Kind;
    internal string Name, Text;

    internal string Display => Kind switch
    {
        ChatKind.Player => Name + "  " + Text,
        ChatKind.Joined => string.Format(CradleNoelsText.cradlenoels_chat_join, Name),
        ChatKind.Left => string.Format(CradleNoelsText.cradlenoels_match_player_left, Name),
        ChatKind.Started => CradleNoelsText.cradlenoels_chat_start,
        ChatKind.Down => string.Format(CradleNoelsText.cradlenoels_chat_down, Name),
        ChatKind.Defeated => string.Format(CradleNoelsText.cradlenoels_chat_defeat, Name, Text),
        ChatKind.Out => string.Format(CradleNoelsText.cradlenoels_chat_out, Name),
        ChatKind.Rescued => string.Format(CradleNoelsText.cradlenoels_chat_rescue, Name, Text),
        ChatKind.PlayerWon => string.Format(CradleNoelsText.cradlenoels_playerwinner, Name),
        ChatKind.TeamWon => string.Format(CradleNoelsText.cradlenoels_roundwinner, Name),
        ChatKind.Cleared => CradleNoelsText.cradlenoels_cleared,
        ChatKind.Failed => CradleNoelsText.cradlenoels_failed,
        ChatKind.TimedOut => CradleNoelsText.cradlenoels_timedout,
        ChatKind.Draw => CradleNoelsText.cradlenoels_draw,
        _ => Text ?? ""
    };

    internal static ChatLine Outcome(RoundScore round, bool personal)
    {
        var kind = round.Winner switch
        {
            RoundScore.Cleared => ChatKind.Cleared,
            RoundScore.Failed => ChatKind.Failed,
            RoundScore.TimedOut => ChatKind.TimedOut,
            0 => ChatKind.Draw,
            _ => personal ? ChatKind.PlayerWon : ChatKind.TeamWon
        };
        string name = kind == ChatKind.PlayerWon ? round.PlayerName(round.Winner - 1)
            : kind == ChatKind.TeamWon ? RoundScore.SideLabel(round.Winner) : "";
        return new ChatLine { Kind = kind, Name = name };
    }

    internal void Write(NetDataWriter w)
    {
        w.Reset(); w.Put((byte)RoomMessage.Chat); w.Put((byte)Kind);
        w.Put(Name ?? ""); w.Put(Text ?? "");
    }

    internal static ChatLine Read(NetDataReader r)
    {
        var kind = (ChatKind)r.GetByte();
        if (kind > ChatKind.Draw) throw new InvalidDataException("Unknown chat message.");
        var line = new ChatLine { Kind = kind, Name = r.GetString(96), Text = r.GetString(RoomSession.ChatLimit) };
        RoomWire.CheckEnd(r);
        return line;
    }
}

internal sealed partial class RoomSession
{
    internal const int ChatLimit = 240;
    internal readonly List<ChatLine> Chat = new();
    internal long ChatRevision { get; private set; }
    private readonly HashSet<int> introduced = new();
    // Joined while the simulation lobby was open and not taken there yet.
    private readonly HashSet<NetPeer> arriving = new();

    private static string Clean(string value, int limit)
    {
        var s = new string((value ?? "").Where(c => !char.IsControl(c) && c != '\u2028' && c != '\u2029').Take(limit).ToArray()).Trim();
        return s.Length > 0 && char.IsHighSurrogate(s[s.Length - 1]) ? s.Substring(0, s.Length - 1) : s;
    }

    internal void RecordDown(int id) => Remember(new ChatLine { Kind = ChatKind.Down, Name = CurrentScore.PlayerName(id) });

    internal void AddNotice(string text, string category = "Match") =>
        Remember(new ChatLine { Kind = ChatKind.Notice, Text = text, Name = category });

    private void Remember(ChatLine line)
    {
        if (Chat.Count == 160) Chat.RemoveAt(0);
        Chat.Add(line);
        ChatRevision++;
        // Keep the journal available during handshakes and scene changes, before the game text service is ready.
        LogRoom(line.Kind == ChatKind.Notice ? $"[Notice] {line.Name} alert displayed." : $"[{line.Kind}] {line.Name} {line.Text}".TrimEnd());
    }

    private void PublishChat(ChatKind kind, RoomPlayer player = null, string text = "")
    {
        string name = player == null ? "" : Clean(player.Nickname, 96);
        if (player != null && name.Length == 0) name = "#" + player.Id;
        var line = new ChatLine { Kind = kind, Name = name, Text = text };
        BroadcastLine(line);
    }

    internal void RecordElimination(int victim)
    {
        if (host == null || !CurrentScore.Eliminate(victim, out int killer)) return;
        string target = CurrentScore.PlayerName(victim);
        BroadcastLine(killer >= 0 ? new ChatLine { Kind = ChatKind.Defeated, Name = CurrentScore.PlayerName(killer), Text = target }
            : new ChatLine { Kind = ChatKind.Out, Name = target });
    }

    internal void RecordRescue(int helper, int target)
    {
        if (host != null) BroadcastLine(new ChatLine { Kind = ChatKind.Rescued, Name = CurrentScore.PlayerName(helper), Text = CurrentScore.PlayerName(target) });
    }

    private void BroadcastLine(ChatLine line)
    {
        Remember(line);
        line.Write(writer);
        foreach (var peer in members.Keys) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    internal void SendChat(string text)
    {
        text = Clean(text, ChatLimit);
        if (!InRoom || disposed || End != RoomEnd.None || text.Length == 0) return;
        if (host != null) PublishChat(ChatKind.Player, Room.LocalPlayer, text);
        else
        {
            writer.Reset(); writer.Put((byte)RoomMessage.Chat); writer.Put(text);
            server.Send(writer, DeliveryMethod.ReliableOrdered);
        }
    }

    private void ReceiveChat(NetPeer peer, NetPacketReader data)
    {
        if (host == null)
        {
            if (peer == server && Room != null) Remember(ChatLine.Read(data));
            return;
        }
        if (!members.TryGetValue(peer, out var sender)) return;
        string text = Clean(data.GetString(ChatLimit), ChatLimit);
        RoomWire.CheckEnd(data);
        if (text.Length > 0) PublishChat(ChatKind.Player, sender, text);
    }
}
