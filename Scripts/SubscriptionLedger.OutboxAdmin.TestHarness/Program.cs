using SubscriptionLedger.OutboxAdmin.TestHarness;

try
{
    await RequeueRun.RunAsync();
    Console.WriteLine("PASS");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL " + ex.Message);
    return 1;
}
