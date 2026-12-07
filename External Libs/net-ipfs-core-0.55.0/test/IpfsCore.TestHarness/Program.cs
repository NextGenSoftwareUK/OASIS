// Exit codes: 0 passed, 1 failed.
var directory = Directory.CreateTempSubdirectory("ipfscore-harness-");
try
{
    Console.WriteLine("PASS  " + IpfsCore.TestHarness.AddressedContentRoundTrip.Run(directory.FullName));
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine("FAIL  " + ex.Message);
    return 1;
}
finally
{
    directory.Delete(true);
}
