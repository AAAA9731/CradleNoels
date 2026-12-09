using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CradleNoels.Room;
using LiteNetLib.Utils;

namespace CradleNoels.Network;

// Pose, Loaded, Begin and Hit are the in-match messages: Pose is a sequenced (unreliable) state stream, the others are reliable.
internal enum RoomMessage : byte { Welcome, Roster, Settings, Profile, Ready, NextFaction, Start, Pose, Loaded, Begin, Hit }
internal enum RoomEnd : byte { None, Lost, Kicked, Password, Ping, Started, Version, Closed }

internal sealed class RoomWireCatalog
{
    private readonly Lazy<Dictionary<string, RoomBattlefield>> maps;
    // Keys are only unique within a kind: a skill and an item can share one.
    private readonly Dictionary<RoomCategory, Lazy<Dictionary<(RoomEntryKind, string), RoomCatalogEntry>>> catalogs = new();

    internal RoomWireCatalog() : this(RoomBattlefield.Load, RoomCatalog.Read) { }
    internal RoomWireCatalog(Func<IReadOnlyList<RoomBattlefield>> areas, Func<RoomCategory, IReadOnlyList<RoomCatalogEntry>> entries)
    {
        maps = new(() => areas().ToDictionary(m => m.ImagePath));
        foreach (RoomCategory value in Enum.GetValues(typeof(RoomCategory)))
        {
            var category = value;
            catalogs[category] = new(() => entries(category).ToDictionary(e => (e.Kind, e.Key)));
        }
    }
    internal RoomBattlefield Map(string key) => maps.Value.TryGetValue(key, out var map) ? map
        : throw new InvalidDataException("Unknown battlefield: " + key);
    internal RoomCatalogEntry Entry(RoomEntryKind kind, string key, string fallback)
    {
        return catalogs[RoomCategories.Of(kind)].Value.TryGetValue((kind, key), out var entry)
            ? entry : new RoomCatalogEntry(key, fallback, kind);
    }
}

internal static class RoomWire
{
    internal const string Protocol = "CradleNoels/lobby/6";

    internal static void WriteSettings(NetDataWriter w, RoomMatchSettings s)
    {
        w.Reset();
        w.Put((byte)RoomMessage.Settings);
        w.Put(s.NextMatchSeed);
        w.Put((byte)s.MainMode);
        w.Put((byte)s.Assignment);
        w.Put(s.FactionCount);
        w.Put((byte)s.Mode);
        w.Put((byte)s.SpawnMode);
        w.Put(s.Rounds);
        w.Put(s.UnlockDangerCap);
        w.Put(s.InitialDanger);
        w.Put((byte)s.MinStrength);
        w.Put((byte)s.MaxStrength);
        w.Put((byte)s.Randomness);
        WriteEntries(w, s.Loadout);
        WriteEntries(w, s.DisabledPlugins);
        WriteEntries(w, s.DisabledSkills);
        WriteEntries(w, s.DisabledMagic);
        w.Put(s.Sequence.Count);
        foreach (var slot in s.Sequence)
        {
            w.Put(slot.Battlefield.ImagePath);
            w.Put(slot.Encounter.UseNative);
            WriteEntries(w, slot.Encounter.Enemies);
        }
    }

    private static void WriteEntries(NetDataWriter writer, IList<RoomConfigEntry> entries)
    {
        writer.Put(entries.Count);
        foreach (var entry in entries)
        {
            writer.Put((byte)entry.Kind);
            writer.Put(entry.Key);
            writer.Put(entry.Name);
            writer.Put(entry.Quantity);
        }
    }

    // Decode a complete snapshot before touching the model currently bound to the UI.
    internal static void ReadSettings(NetDataReader reader, RoomMatchSettings target, RoomWireCatalog content)
    {
        var config = new MatchConfiguration
        {
            Version = 1, Seed = reader.GetInt(), MainMode = (GameMode)reader.GetByte(),
            Assignment = (FactionAssignment)reader.GetByte(), FactionCount = reader.GetInt(),
            RoundOrder = (RotationMode)reader.GetByte(), SpawnMode = (EnemySpawnMode)reader.GetByte(),
            Rounds = reader.GetInt(), UnlockDangerCap = reader.GetBool(), InitialDanger = reader.GetInt(),
            MinStrength = reader.GetByte(), MaxStrength = reader.GetByte(), Randomness = reader.GetByte(),
            Loadout = ReadEntries(reader),
            DisabledPlugins = ReadEntries(reader),
            DisabledSkills = ReadEntries(reader),
            DisabledMagic = ReadEntries(reader)
        };
        config.Sequence = new MatchConfiguration.Round[ReadCount(reader, 7)];
        for (int i = 0; i < config.Sequence.Length; i++)
        {
            config.Sequence[i] = new MatchConfiguration.Round
            {
                Battlefield = reader.GetString(), UseNative = reader.GetBool(), Enemies = ReadEntries(reader)
            };
        }
        CheckEnd(reader);
        config.Apply(target, content);
    }

    private static MatchConfiguration.Entry[] ReadEntries(NetDataReader reader)
    {
        var entries = new MatchConfiguration.Entry[ReadCount(reader, 9)];
        for (int i = 0; i < entries.Length; i++)
        {
            entries[i] = new MatchConfiguration.Entry
            {
                Kind = (RoomEntryKind)reader.GetByte(), Key = reader.GetString(), Name = reader.GetString(),
                Quantity = reader.GetInt()
            };
        }
        return entries;
    }

    internal static void WriteProfile(NetDataWriter w, RoomPlayer player)
    {
        w.Put(player.Nickname);
        w.Put((byte)player.SkinIndex);
        w.Put(player.NicknameBackground ?? -1);
    }

    internal static (string Name, byte Skin, int? Background) ReadProfile(NetDataReader reader)
    {
        if (!reader.TryGetString(out string name) || name.Length > 16 || reader.AvailableBytes < 5)
            throw new InvalidDataException("Invalid player profile.");
        byte skin = reader.GetByte();
        int rgb = reader.GetInt();
        if (skin >= NoelSkins.Count || rgb is < -1 or > 0xFFFFFF)
            throw new InvalidDataException("Invalid player appearance.");
        return (name, skin, rgb == -1 ? null : rgb);
    }

    internal static void WriteRoster(NetDataWriter w, RoomViewModel room)
    {
        w.Reset();
        w.Put((byte)RoomMessage.Roster);
        w.Put(room.Players.Count);
        foreach (var p in room.Players)
        {
            w.Put(p.Id);
            WriteProfile(w, p);
            w.Put(p.RandomBackground);
            w.Put(p.Faction);
            w.Put(p.Ready);
        }
    }

    internal static void ReadRoster(NetDataReader reader, RoomViewModel room)
    {
        int count = ReadCount(reader, 20);
        var members = new List<(int id, string name, byte skin, int? background, int randomBackground, int faction, bool ready)>();
        var ids = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            var id = reader.GetInt();
            var profile = ReadProfile(reader);
            int randomBackground = reader.GetInt(), faction = reader.GetInt();
            if (randomBackground is < 0 or > 0xFFFFFF || faction < 0 || id < 0 || !ids.Add(id) || !reader.TryGetBool(out bool ready))
                throw new InvalidDataException("Invalid player row.");
            members.Add((id, profile.Name, profile.Skin, profile.Background, randomBackground, faction, ready));
        }
        CheckEnd(reader);
        if (!ids.Contains(0) || !ids.Contains(room.LocalPlayer.Id)) throw new InvalidDataException("Missing room member.");
        var existing = room.Players.ToDictionary(p => p.Id);
        foreach (var old in existing.Values.Where(p => !ids.Contains(p.Id))) room.Players.Remove(old);
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i];
            if (!existing.TryGetValue(m.id, out var p))
            {
                p = new RoomPlayer(m.id, m.id == 0, false, false);
                room.Players.Insert(i, p);
            }
            else if (room.Players[i] != p) room.Players.Move(room.Players.IndexOf(p), i);
            // Locally edited text can be newer than a profile echo already in flight.
            if (!p.IsLocal)
            {
                p.Nickname = m.name;
                p.SkinIndex = m.skin;
                p.NicknameBackground = m.background;
            }
            p.RandomBackground = m.randomBackground;
            p.Faction = m.faction;
            room.SetReady(p, m.ready);
        }
    }

    private static int ReadCount(NetDataReader r, int smallestRow)
    {
        int count = r.GetInt();
        if (count < 0 || count > r.AvailableBytes / smallestRow) throw new InvalidDataException("Invalid row count.");
        return count;
    }

    internal static void CheckEnd(NetDataReader r)
    {
        if (r.AvailableBytes != 0) throw new InvalidDataException("Invalid room packet length.");
    }
}
