using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.UnitTests;

/// <summary>A key that cannot be read is reported by the name of its setting: the value is in neither the reply nor the log.</summary>
[TestClass]
public class EvmActivationMessageTests
{
    private const string Marker = "MARKER-made-up-key-not-hex";

    [TestMethod]
    public Task ActivationNamesTheSettingOnly() => AssertNamesTheSettingOnly(
        new NextGenSoftware.OASIS.API.Providers.EthereumOASIS.EthereumOASIS("http://127.0.0.1:1", Marker, 31337, "0x0000000000000000000000000000000000000001"));


    private static async Task AssertNamesTheSettingOnly(IOASISStorageProvider provider)
    {
        var logged = new List<string>();
        void Capture(object sender, OASISErrorHandling.OASISErrorEventArgs e) => logged.Add($"{e.Reason} {e.Exception}");
        OASISErrorHandling.OnError += Capture;
        try
        {
            var result = await provider.ActivateProviderAsync();

            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "ChainPrivateKey is not a valid key");
            Assert.IsFalse($"{result.Message} {result.DetailedMessage} {result.Exception}".Contains("MARKER"), "the reply carries the value");
            Assert.IsTrue(logged.Count > 0, "the failure is logged");
            Assert.IsFalse(logged.Any(line => line.Contains("MARKER")), "the log carries the value");
        }
        finally { OASISErrorHandling.OnError -= Capture; }
    }
}
