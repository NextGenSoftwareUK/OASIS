using NextGenSoftware.OASIS.ONET.TestHarness;

try
{
    Console.WriteLine("PASS  " + await OnetSyncRoundTrip.RunAsync());
    return 0;
}
catch (Exception error)
{
    Console.WriteLine("FAIL  " + error.Message);
    return 1;
}
