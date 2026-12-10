using System;
using System.Collections.Generic;
using System.IO;
using LiteNetLib.Utils;
using m2d;
using nel;

namespace CradleNoels.Shadow;

internal readonly struct NoelStatus
{
    internal readonly byte Id, Level, Count;
    internal readonly float Age;
    internal readonly int Duration;

    internal NoelStatus(byte id, byte level, byte count, float age, int duration)
    {
        Id = id; Level = level; Count = count; Age = age; Duration = duration;
    }

    internal static NoelStatus[] Capture(M2Ser ser)
    {
        if (ser.Length == 0) return Array.Empty<NoelStatus>();
        var active = new List<NoelStatus>(ser.Length);
        for (int i = 0; i < ser.Length; i++)
        {
            var item = ser.Get(i);
            if (item.isActive()) active.Add(new NoelStatus((byte)item.id, item.level, item.level_count, item.af, item.maxt));
        }
        return active.ToArray();
    }

    internal static void Write(NetDataWriter writer, NoelStatus[] statuses)
    {
        writer.Put((byte)statuses.Length);
        foreach (var item in statuses)
        {
            writer.Put(item.Id); writer.Put(item.Level); writer.Put(item.Count);
            writer.Put(item.Age); writer.Put(item.Duration);
        }
    }

    internal static NoelStatus[] Read(NetDataReader reader)
    {
        int count = reader.GetByte();
        if (count > (int)SER.__MAX) throw new InvalidDataException("Too many player statuses.");
        var items = new NoelStatus[count];
        ulong bits = 0;
        for (int i = 0; i < count; i++)
        {
            byte id = reader.GetByte(), level = reader.GetByte(), stacks = reader.GetByte();
            float age = reader.GetFloat();
            int duration = reader.GetInt();
            if (id >= (int)SER.__MAX || (bits & (1UL << id)) != 0 || !float.IsFinite(age) || age < 0f || duration == 0)
                throw new InvalidDataException("Invalid player status.");
            bits |= 1UL << id;
            items[i] = new NoelStatus(id, level, stacks, age, duration);
        }
        return items;
    }

    // Populate the puppet's queryable status list without dispatching local damage, cures or HUD callbacks.
    internal static void Apply(M2Ser ser, NoelStatus[] statuses)
    {
        ser.Alloc(statuses.Length);
        ulong bits = 0;
        for (int i = 0; i < statuses.Length; i++)
        {
            var s = statuses[i];
            var item = ser.Get(i);
            item.id = (SER)s.Id; item.level = s.Level; item.level_count = s.Count;
            item.af = s.Age; item.maxt = s.Duration;
            bits |= 1UL << s.Id;
        }
        ser.LEN = statuses.Length;
        if (bits != ser.ser_bits) ser.resetFlags();
        ser.pre_ser_bits = ser.ser_bits = bits;
    }
}
