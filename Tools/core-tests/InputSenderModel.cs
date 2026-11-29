using System;
using System.Collections.Generic;
using Unity.Mathematics;

// farmflow C3-0 (2026-11-15, work/2026-11/2026-11-14-밭일구기멈춤/farmrange-design-34.md 2.1 / 6.2, farmflow-c1-review.md
// T3): the mod's input sender (AIPlayerSpikeMod.Step3_Drive, route A 1145-1172 and route B 1185-1208, with the bits of
// AIBody.UseBitFor and the rotate bit of the design's 2.1) copied line for line, and the way of its entries to the server.
// - A frame writes the tick it sees: route A the thin client's ServerTick = the server's next tick + Lead (its prediction
//   runs ahead), route B the server's next tick. Two frames of one tick write the same tick (the later write wins, as
//   AddCommandData keeps one input per tick); one frame over three ticks writes only its own tick (and the two ahead when a
//   bit is on: review G4).
// - Route A's entries reach the server Delay ticks after the frame (0-4); an entry there after its tick was simulated is
//   late: that tick took an older one. Route B writes the server's own buffer (there at once).
// - The server's input for a tick n (GetDataAtTick): the entry of the largest tick <= n among those there by n, the latest
//   written version of that tick.
// - NoPrefill / PrefillAfterBit are not the mod: the sensitivity of the checks (without the next two ticks, or with them
//   copied after the bit, a frame over three ticks repeats the bit).
// The bits come from the caller (UseBit / RotBit with the tick the input goes to): PressQueue / AIRotateGate, the mod's
// own Core classes.
public sealed class InputSenderModel
{
    public struct Ci { public int slot; public bool primary, secondary, use, rot, aim; public float2 point; public int2 tile; }   // aim: farmflow C4 (the fake's PlacementCD)
    struct Entry { public int tick, arrive; public Ci ci; }

    public bool RouteB;
    public int Lead = 2, Delay;
    public bool NoPrefill, PrefillAfterBit;
    public Func<uint, bool> UseBit = t => false, RotBit = t => false;
    readonly List<Entry> _buf = new List<Entry>();
    public readonly List<string> Writes = new List<string>();   // "tick[use][rot]" per AddCommandData, for a failing check's message
    public int Frames { get; private set; }

    // one frame of the sender with the body's input ci; serverLast = the server's last simulated tick. Returns the tick the
    // input went to (the trace tick)
    public int Frame(Ci ci, int serverLast)
    {
        Frames++;
        if (!RouteB)
        {
            uint T = (uint)(serverLast + 1 + Lead);
            int arrive = serverLast + 1 + Delay;
            bool press = UseBit(T);
            bool rot = RotBit(T);
            var ciOff = ci;
            if (press) ci.use = true;
            if (rot) ci.rot = true;
            if (PrefillAfterBit) ciOff = ci;
            if (!NoPrefill && (press || rot))
                for (uint k = 1; k <= 2; k++) Add((int)(T + k), arrive, ciOff);
            Add((int)T, arrive, ci);
            return (int)T;
        }
        else
        {
            uint T = (uint)(serverLast + 1);
            bool pressB = UseBit(T);
            bool rotB = RotBit(T);
            for (uint i = 0; i < 3; i++)
            {
                var ciB = ci;
                if (pressB && i == 0) ciB.use = true;
                if (rotB && i == 0) ciB.rot = true;
                Add((int)(T + i), serverLast + 1, ciB);
            }
            return (int)T;
        }
    }

    void Add(int tick, int arrive, Ci ci)
    {
        _buf.Add(new Entry { tick = tick, arrive = arrive, ci = ci });
        Writes.Add($"{tick}{(ci.use ? "u" : "")}{(ci.rot ? "r" : "")}");
    }

    // the server's input for tick n (false = none yet)
    public bool At(int n, out FakeFarmGame.Input inp)
    {
        inp = default; int best = int.MinValue; bool any = false; Ci ci = default;
        foreach (var e in _buf) if (e.arrive <= n && e.tick <= n && e.tick >= best) { best = e.tick; ci = e.ci; any = true; }
        _buf.RemoveAll(e => e.tick < n - 16);
        if (!any) return false;
        inp = new FakeFarmGame.Input { tick = best, slot = ci.slot, primary = ci.primary, secondary = ci.secondary, use = ci.use, rot = ci.rot, aim = ci.aim, point = ci.point, tile = ci.tile };
        return true;
    }
}
