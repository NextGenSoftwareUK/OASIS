using System;
using NextGenSoftware.OASIS.Providers.Shared.S3.TestSupport;

try
{
    await S3RoundTrip.RunAsync(step => Console.WriteLine("OK " + step));
    Console.WriteLine("PASS Shared.S3 object backend");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL " + error.Message);
    return 1;
}
