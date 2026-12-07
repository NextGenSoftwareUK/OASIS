using System;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.TestSupport;

try
{
    await KeyValueProviderRoundTrip.RunAsync(step => Console.WriteLine("OK " + step));
    Console.WriteLine("PASS Shared.KeyValueStorage provider base");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL " + error.Message);
    return 1;
}
