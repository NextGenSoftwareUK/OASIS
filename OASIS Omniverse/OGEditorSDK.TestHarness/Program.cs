using OGEditorSDK.TestHarness;

try
{
    Console.WriteLine("PASS  " + MapRoundTrip.Run());
    return 0;
}
catch (Exception error)
{
    Console.WriteLine("FAIL  " + error.Message);
    return 1;
}
