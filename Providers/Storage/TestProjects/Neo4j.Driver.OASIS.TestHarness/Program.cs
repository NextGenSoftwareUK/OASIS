using System;
using Neo4j.Driver.OASIS.TestSupport;

try
{
    await BoltRoundTrip.RunAsync(step => Console.WriteLine("OK " + step));
    Console.WriteLine("PASS Neo4j.Driver.OASIS");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine("FAIL " + error.Message);
    return 1;
}
