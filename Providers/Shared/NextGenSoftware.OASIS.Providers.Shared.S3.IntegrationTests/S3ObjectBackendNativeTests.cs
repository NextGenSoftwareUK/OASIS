using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.S3.TestSupport;

namespace NextGenSoftware.OASIS.Providers.Shared.S3.IntegrationTests;

[TestClass]
public class S3ObjectBackendNativeTests
{
    [TestMethod]
    public Task ObjectBackendHonoursItsContractOnARealS3Engine() => S3RoundTrip.RunAsync(System.Console.WriteLine);
}
