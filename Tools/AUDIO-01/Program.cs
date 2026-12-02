using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using Raid.Voice;

var cases = new List<object>();
foreach (int rtt in new[] { 50, 100, 200 })
    foreach (int loss in new[] { 0, 3, 5, 10 })
        cases.Add(SimulatePath(rtt, loss));

var receipt = new { paths = cases, soak = SimulateHour() };
Console.WriteLine(JsonSerializer.Serialize(receipt, new JsonSerializerOptions { WriteIndented = true }));

static object SimulatePath(int rtt, int loss)
{
    const int frames = 6000;
    var path = new List<(int arrival, int index)>();
    var random = new Random(4101);
    for (int i = 0; i < frames; i++)
    {
        double chance = random.NextDouble();
        int jitter = random.Next(-18, 19);
        int extra = random.NextDouble() < .025 ? 65 : 0;
        bool duplicate = random.NextDouble() < .015;
        if (chance * 100 < loss) continue;
        int arrival = i * 20 + rtt / 2 + jitter + extra;
        path.Add((arrival, i));
        if (duplicate) path.Add((arrival + 9, i));
    }
    path.Sort();
    var queue = new VoiceJitter();
    var lag = new List<int>();
    byte[] token = new byte[4];
    int cursor = 0, last = -1, high = 0;
    for (int clock = 0; clock < frames * 20 + 600; clock += 5)
    {
        while (cursor < path.Count && path[cursor].arrival <= clock)
        {
            int index = path[cursor++].index;
            BinaryPrimitives.WriteInt32LittleEndian(token, index);
            queue.Push(unchecked((uint)(index - 3000)), token, 0, token.Length, clock * .001);
            high = Math.Max(high, queue.Count);
        }
        while (queue.Pop(clock * .001, out var data, out int length))
        {
            int index = BinaryPrimitives.ReadInt32LittleEndian(data);
            if (index <= last || length != 4) throw new InvalidOperationException("Duplicate or unordered playback");
            last = index;
            lag.Add(clock - index * 20);
        }
    }
    if (high > 12 || queue.Count != 0 || last < frames - 10 || lag.Max() > 500)
        throw new InvalidOperationException("Queue failed to drain on time");
    lag.Sort();
    return new { rtt, loss, produced = frames, dequeued = lag.Count, queueHigh = high,
        medianMs = lag[lag.Count / 2], p95Ms = lag[(int)Math.Ceiling(.95 * lag.Count) - 1],
        maxMs = lag[^1], late = queue.Late, duplicates = queue.Duplicate };
}

static object SimulateHour()
{
    const int peers = 3, rate = 48000;
    var queues = Enumerable.Range(0, peers).Select(_ => new VoiceJitter()).ToArray();
    var streams = Enumerable.Range(0, peers).Select(_ => new VoicePcm(rate)).ToArray();
    byte[] packet = new byte[100], decoded = new byte[rate / 50 * 2];
    float[] output = new float[rate / 50];
    for (int i = 0; i < decoded.Length; i += 2)
        BinaryPrimitives.WriteInt16LittleEndian(decoded.AsSpan(i), 1000);

    int high = 0, blocks = 0;
    void Pump(int tick)
    {
        double now = tick * .02;
        for (int peer = 0; peer < peers; peer++)
        {
            var queue = queues[peer];
            if (tick % 17 != peer) queue.Push((uint)tick, packet, 0, packet.Length, now);
            high = Math.Max(high, queue.Count);
            while (queue.Pop(now, out _, out _)) { streams[peer].Write(decoded, decoded.Length); blocks++; }
            streams[peer].Read(output);
        }
    }
    for (int i = 0; i < 150; i++) Pump(i);
    long start = Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 150; i < 180150; i++) Pump(i);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
    if (allocated != 0 || high > 12) throw new InvalidOperationException("Steady state allocation or queue regression");
    return new { minutes = 60, peers, rate, blocks, allocated, queueHigh = high, wallSeconds = seconds,
        underruns = streams.Select(s => s.Underruns).ToArray() };
}
