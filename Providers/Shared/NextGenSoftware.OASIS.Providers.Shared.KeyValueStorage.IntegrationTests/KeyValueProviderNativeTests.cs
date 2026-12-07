using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.TestSupport;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.IntegrationTests;

[TestClass]
public class KeyValueProviderNativeTests
{
    [TestMethod]
    public Task ProviderBaseRoundTripsHolonsOnARealEngine() => KeyValueProviderRoundTrip.RunAsync(System.Console.WriteLine);
}
