using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain.TestSupport;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.IntegrationTests;

[TestClass]
public class TrackerContractNativeTests
{
    [TestMethod]
    public Task RealTrackersHoldTheContract() => TrackerContract.RunAsync(System.Console.WriteLine);
}
