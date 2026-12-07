using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Apollo.Server.TestSupport;

namespace NextGenSoftware.OASIS.API.Core.Apollo.Server.IntegrationTests;

[TestClass]
public class ApolloServerNativeTests
{
    [TestMethod]
    public Task ServerStartsAnswersGraphQlAndStops() => ApolloRoundTrip.RunAsync(System.Console.WriteLine);
}
