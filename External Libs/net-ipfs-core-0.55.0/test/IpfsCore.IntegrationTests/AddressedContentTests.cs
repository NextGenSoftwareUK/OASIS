using IpfsCore.TestHarness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IpfsCore.IntegrationTests;

[TestClass]
public class AddressedContentTests
{
    [TestMethod, TestCategory("Integration")]
    public void A_file_is_verified_from_its_stored_address()
    {
        var directory = Directory.CreateTempSubdirectory("ipfscore-test-");
        try { AddressedContentRoundTrip.Run(directory.FullName); }
        finally { directory.Delete(true); }
    }
}
