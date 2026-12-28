// Where a traced run spends processor time and allocates, by OASIS source line.
// Usage: TraceHotspots <file.nettrace> <folder holding the PDBs> [rows]
// Processor time: managed CPU samples, leaving out idle waits. Memory: the runtime's allocation ticks (about one per
// 100 KB), weighted by bytes. Each is charged to the deepest OASIS frame on its stack.
using Microsoft.Diagnostics.Symbols;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

string[] idle = { "RunFinalizers", "LowLevelLifoSemaphore.Wait", "WaitHandle.WaitOne", "Monitor.Wait", "ManualResetEventSlim.Wait" };
int rows = args.Length > 2 ? int.Parse(args[2]) : 25;
using var log = new TraceLog(TraceLog.CreateFromEventPipeDataFile(args[0]));
using var symbols = new SymbolReader(TextWriter.Null, args[1]) { SecurityCheck = _ => true };

var lines = new Dictionary<TraceCodeAddress, string>();
string Line(TraceCodeAddress address)
{
    if (lines.TryGetValue(address, out var known)) return known;
    var source = address.GetSourceLine(symbols);
    var file = source?.SourceFile?.BuildTimeFilePath;
    // The path on the build machine, from the repository root on.
    if (file != null && file.LastIndexOf("/OASIS/", StringComparison.Ordinal) is var at and >= 0) file = file[(at + 7)..];
    return lines[address] = file == null ? address.FullMethodName : $"{file}:{source.LineNumber}  {address.Method?.FullMethodName.Split('(')[0]}";
}

var cpu = new Tally();
var memory = new Tally();
var types = new Tally();
foreach (var data in log.Events)
{
    double weight;
    Tally tally;
    if (data.ProviderName == "Microsoft-DotNETCore-SampleProfiler")
    {
        if (data.PayloadByName("Type")?.ToString() != "Managed") continue;
        var leaf = data.CallStack()?.CodeAddress.FullMethodName ?? "";
        if (idle.Any(leaf.Contains)) continue;
        (tally, weight) = (cpu, 1);
    }
    else if (data is GCAllocationTickTraceData tick)
    {
        (tally, weight) = (memory, tick.AllocationAmount64);
        types.Add(tick.TypeName, weight);
    }
    else continue;

    var found = "(no OASIS frame)";
    for (var frame = data.CallStack(); frame != null; frame = frame.Caller)
        if (frame.CodeAddress.ModuleName.StartsWith("NextGenSoftware", StringComparison.Ordinal)) { found = Line(frame.CodeAddress); break; }
    tally.Add(found, weight);
}

cpu.Print("Processor time, by OASIS source line (% of busy samples)", rows);
memory.Print($"Memory allocated, by OASIS source line (% of {memory.Total / 1048576:F0} MB)", rows);
types.Print("Memory allocated, by type (%)", rows);
return memory.Total > 0 && cpu.Total > 0 ? 0 : 1;

sealed class Tally : Dictionary<string, double>
{
    public double Total { get; private set; }
    public new void Add(string key, double weight) { this[key] = this.GetValueOrDefault(key) + weight; Total += weight; }
    public void Print(string title, int rows)
    {
        Console.WriteLine("\n" + title);
        foreach (var row in this.OrderByDescending(r => r.Value).Take(rows)) Console.WriteLine($"{100 * row.Value / Total,6:F1}  {row.Key}");
    }
}
