using System;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain.TestSupport;

try
{
    await TrackerContract.RunAsync(step => Console.WriteLine("OK " + step));
    Console.WriteLine("PASS Shared.CrossChain tracker contract");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL " + error.Message);
    return 1;
}
