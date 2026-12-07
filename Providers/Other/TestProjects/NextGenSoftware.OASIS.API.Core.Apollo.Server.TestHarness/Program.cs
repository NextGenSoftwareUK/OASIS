using System;
using NextGenSoftware.OASIS.API.Core.Apollo.Server.TestSupport;

try
{
    await ApolloRoundTrip.RunAsync(step => Console.WriteLine("OK " + step));
    Console.WriteLine("PASS Apollo server");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL " + error.Message);
    return 1;
}
