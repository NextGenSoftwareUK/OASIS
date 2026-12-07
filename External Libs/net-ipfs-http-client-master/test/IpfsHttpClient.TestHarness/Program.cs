// Exit codes: 0 passed, 1 failed.
try
{
    Console.WriteLine("PASS  " + await IpfsHttpClient.TestHarness.DaemonRoundTrip.RunAsync());
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine("FAIL  " + ex.Message);
    return 1;
}
