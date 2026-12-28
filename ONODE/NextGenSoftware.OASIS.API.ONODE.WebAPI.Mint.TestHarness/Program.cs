/// <summary>Runs the mint quota and Founders flows end to end against a disposable replica set.</summary>
public static class Program
{
    public static async Task<int> Main()
    {
        await using var world = await LoopbackFounders.CreateAsync();
        int failures = 0;
        foreach (var (name, run) in new (string, Func<LoopbackFounders, Task>)[]
        {
            (nameof(MintScenarios.ParallelReservationsNeverPassTheLimit), MintScenarios.ParallelReservationsNeverPassTheLimit),
            (nameof(MintScenarios.AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt), MintScenarios.AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt)
        })
        {
            try { await run(world); Console.WriteLine("PASS " + name); }
            catch (Exception exception) { failures++; Console.WriteLine($"FAIL {name}: {exception.Message}"); }
        }
        foreach (var (plan, meter, limit) in MintScenarios.PlanLimits)
        {
            try { await MintScenarios.APlanMintsUpToItsLimitThenIsRefused(world, plan, meter, limit); Console.WriteLine($"PASS {plan} {meter} {limit}"); }
            catch (Exception exception) { failures++; Console.WriteLine($"FAIL {plan} {meter}: {exception.Message}"); }
        }
        return failures == 0 ? 0 : 1;
    }
}
