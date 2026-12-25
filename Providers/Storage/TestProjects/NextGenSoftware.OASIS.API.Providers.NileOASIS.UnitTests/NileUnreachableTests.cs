using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.UnitTests;

[TestClass]
public class NileUnreachableTests
{
    [TestMethod]
    public async Task Activating_against_a_closed_port_fails_with_a_message()
    {
        var provider = new NileOASIS("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=3");

        var activated = await provider.ActivateProviderAsync();

        Assert.IsTrue(activated.IsError);
        Assert.IsFalse(string.IsNullOrWhiteSpace(activated.Message));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
