using System.Diagnostics;
using System.Runtime.InteropServices;

namespace InterruptMonitor;

internal sealed class Counters
{
    // Native x64 layouts. Fail closed if Windows returns a different buffer length.
    private const int ProcessorPerformance = 8, PerformanceSize = 48;
    private const int InterruptInformation = 23, InterruptSize = 24;
    private const int InterruptCount = 40, DpcCount = 4, ContextSwitches = 0;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int cls, [Out] byte[] buf, int size, out int returned);

    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemCpuSetInformation([Out] byte[] buf, uint size, out uint written, IntPtr process, uint flags);

    private sealed class Frame(int n)
    {
        internal readonly byte[] Perf = new byte[n * PerformanceSize];
        internal readonly byte[] Irq = new byte[n * InterruptSize];
        internal long Stamp;

        internal void Take()
        {
            if (NtQuerySystemInformation(ProcessorPerformance, Perf, Perf.Length, out int nr) != 0 || nr != Perf.Length ||
                NtQuerySystemInformation(InterruptInformation, Irq, Irq.Length, out nr) != 0 || nr != Irq.Length)
                throw new InvalidOperationException("Windows konnte die CPU-Zähler nicht vollständig lesen.");
            Stamp = Stopwatch.GetTimestamp();
        }
    }

    private Frame last, cur;
    internal int Count
    {
        get;
    }
    internal double[,] Rates
    {
        get;
    }
    internal string[] Core
    {
        get;
    }
    internal int[] CoreGroup
    {
        get;
    }

    internal Counters()
    {
        // Process quotas or affinity may reduce Environment.ProcessorCount. The native
        // counters always cover the system, so size them using the active CPU count.
        Count = (int)GetActiveProcessorCount(0);
        if (RuntimeInformation.OSArchitecture != Architecture.X64 || !Environment.Is64BitProcess ||
            GetActiveProcessorGroupCount() != 1 || Count is < 1 or > 64)
            throw new NotSupportedException("Diese Version benötigt Windows x64 mit einer Prozessorgruppe und bis zu 64 logischen CPUs.");

        last = new(Count);
        cur = new(Count);
        Rates = new double[Count, 3];
        Core = new string[Count];
        Array.Fill(Core, "–");
        CoreGroup = Enumerable.Range(0, Count).ToArray();
        ReadTopology();
        Reset();
    }

    private void ReadTopology()
    {
        var data = new byte[65536];
        if (!GetSystemCpuSetInformation(data, (uint)data.Length, out uint end, IntPtr.Zero, 0) || end > data.Length)
            return;
        var cores = new SortedDictionary<int, byte>();
        for (int i = 0; i + 24 <= end;)
        {
            int len = BitConverter.ToInt32(data, i);
            if (len < 24 || len > end - i)
                return;
            if (BitConverter.ToInt32(data, i + 4) == 0 && BitConverter.ToUInt16(data, i + 12) == 0 && data[i + 14] < Count)
                cores[data[i + 14]] = data[i + 15];
            i += len;
        }
        var ids = new Dictionary<byte, int>();
        foreach (var (cpu, key) in cores)
        {
            bool smt = ids.ContainsKey(key);
            if (!smt)
                ids[key] = ids.Count;
            CoreGroup[cpu] = ids[key];
            Core[cpu] = "C" + ids[key] + (smt ? " SMT" : "");
        }
    }

    internal void Reset() => last.Take();

    // The counters are unsigned 32-bit values and may wrap between samples.
    internal static uint Delta(uint start, uint end) => unchecked(end - start);

    private static uint Diff(byte[] a, byte[] b, int at) =>
        Delta(BitConverter.ToUInt32(a, at), BitConverter.ToUInt32(b, at));

    internal double Read()
    {
        cur.Take();
        double dt = Stopwatch.GetElapsedTime(last.Stamp, cur.Stamp).TotalSeconds;
        if (dt <= 0)
            throw new InvalidOperationException("Zeitmessung fehlgeschlagen.");
        for (int i = 0; i < Count; i++)
        {
            Rates[i, 0] = Diff(last.Perf, cur.Perf, i * PerformanceSize + InterruptCount) / dt;
            Rates[i, 1] = Diff(last.Irq, cur.Irq, i * InterruptSize + DpcCount) / dt;
            Rates[i, 2] = Diff(last.Irq, cur.Irq, i * InterruptSize + ContextSwitches) / dt;
        }
        (last, cur) = (cur, last);
        return dt;
    }
}
