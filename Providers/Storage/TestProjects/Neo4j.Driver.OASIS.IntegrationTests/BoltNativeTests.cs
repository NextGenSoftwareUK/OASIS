using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver.OASIS.TestSupport;

namespace Neo4j.Driver.OASIS.IntegrationTests;

[TestClass]
public class BoltNativeTests
{
    [TestMethod]
    public Task PinnedDriverRoundTripsOnARealServer() => BoltRoundTrip.RunAsync(System.Console.WriteLine);
}
