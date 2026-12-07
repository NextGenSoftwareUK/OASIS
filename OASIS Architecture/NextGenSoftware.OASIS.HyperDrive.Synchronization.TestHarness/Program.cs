using NextGenSoftware.OASIS.HyperDrive.Synchronization.TestHarness;

try
{
    Console.WriteLine("PASS  " + await SyncRoundTrip.RunAsync());
    return 0;
}
catch (Exception error)
{
    Console.WriteLine("FAIL  " + error.Message);
    return 1;
}
