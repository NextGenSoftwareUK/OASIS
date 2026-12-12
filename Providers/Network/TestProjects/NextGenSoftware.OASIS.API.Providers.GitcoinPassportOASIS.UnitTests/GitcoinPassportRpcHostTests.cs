using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.GitcoinPassportOASIS.UnitTests;

[TestClass]
public sealed class GitcoinPassportRpcHostTests
{
    private static string Config(string rpcUrl) => "{\"schema\":1,\"rpcUrl\":\"" + rpcUrl + "\",\"chainId\":\"0x2105\"," +
        "\"addresses\":[\"0xaa24a127d10c68c8f9ac06199aa606953cd82ee7\",\"0x90e2c4472df225e8d31f44725b75ffaa244d5d33\",\"0x45fa2e93d79fc44d44b697a94330031b8ccbf68e\"]," +
        "\"sourceOwner\":\"6f1d0f1a-2c3b-4d5e-8f90-1a2b3c4d5e6f\"}";

    [DataTestMethod]
    [DataRow("https://mainnet.base.org")]
    [DataRow("https://base.gateway.tenderly.co")]
    public void ReviewedBaseHostsAreAccepted(string rpcUrl)
    {
        using var source = GitcoinPassportPublicContractMetadataSource.FromJson(Config(rpcUrl));
        Assert.IsNotNull(source);
    }

    [DataTestMethod]
    [DataRow("https://rpc.example.org")]
    [DataRow("https://base.gateway.tenderly.co:8443")]
    public void OtherHostsAndPortsAreRejected(string rpcUrl)
        => Assert.ThrowsException<ArgumentException>(() => GitcoinPassportPublicContractMetadataSource.FromJson(Config(rpcUrl)));
}
