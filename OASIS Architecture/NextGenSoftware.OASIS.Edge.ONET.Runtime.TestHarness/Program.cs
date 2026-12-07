using NextGenSoftware.OASIS.Edge.ONET.Runtime.TestHarness;

try
{
    Console.WriteLine("PASS  " + await EdgeOnetRuntimeRoundTrip.RunAsync());
    return 0;
}
catch (Exception error)
{
    Console.WriteLine("FAIL  " + error.Message);
    return 1;
}
