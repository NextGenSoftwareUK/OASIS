using SubscriptionLedger.Migration.TestHarness;

try
{
    await SigningRun.SignAndVerifyAsync();
    Console.WriteLine("PASS");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL " + ex.Message);
    return 1;
}
