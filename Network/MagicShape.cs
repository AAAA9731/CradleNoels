using LiteNetLib.Utils;
using nel;

namespace CradleNoels.Network;

// Per-cast notifier geometry after the owner's equipment, charge and collision adjustments.
internal struct MagicShape
{
    private float x, y, radius, angle, length, speed, acceleration, start, end, duration, time;
    private int flags;

    internal MagicShape(MagicNotifiear.MnHit hit)
    {
        x = hit.x; y = hit.y; radius = hit.thick; angle = hit.agR; length = hit.len; speed = hit.v0;
        acceleration = hit.accel; start = hit.accel_mint; end = hit.accel_maxt; duration = hit.maxt; time = hit.time; flags = hit.flags;
    }

    internal void Apply(MagicNotifiear.MnHit hit)
    {
        hit.x = x; hit.y = y; hit.thick = radius; hit.agR = angle; hit.len = length; hit.v0 = speed;
        hit.accel = acceleration; hit.accel_mint = start; hit.accel_maxt = end; hit.maxt = duration; hit.time = time; hit.flags = flags;
        hit.need_fine = false;
    }

    internal void Write(NetDataWriter w)
    {
        w.Put(x); w.Put(y); w.Put(radius); w.Put(angle); w.Put(length); w.Put(speed); w.Put(acceleration);
        w.Put(start); w.Put(end); w.Put(duration); w.Put(time); w.Put(flags);
    }

    internal static MagicShape Read(NetDataReader r) => new()
    {
        x = MagicEvent.Value(r), y = MagicEvent.Value(r), radius = MagicEvent.Value(r), angle = MagicEvent.Value(r),
        length = MagicEvent.Value(r), speed = MagicEvent.Value(r), acceleration = MagicEvent.Value(r),
        start = MagicEvent.Value(r), end = MagicEvent.Value(r), duration = MagicEvent.Value(r), time = MagicEvent.Value(r), flags = r.GetInt()
    };
}
