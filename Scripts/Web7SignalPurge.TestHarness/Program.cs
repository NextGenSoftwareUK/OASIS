using Web7SignalPurge.TestHarness;

try
{
    await DryRun.RunAsync();
    Console.WriteLine("PASS");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL " + ex.Message);
    return 1;
}
