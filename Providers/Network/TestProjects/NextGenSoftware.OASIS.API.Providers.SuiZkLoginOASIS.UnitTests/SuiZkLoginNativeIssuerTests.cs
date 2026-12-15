using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS.UnitTests;

[TestClass]
public sealed class SuiZkLoginNativeIssuerTests
{
    [TestMethod]
    public async Task ImportsReviewedIssuersAndProjectsAuthenticatorFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "sui-zklogin-issuers/mainnet";
        var connection = new NativeConnection { ["issuers"] = "https://appleid.apple.com,https://accounts.google.com" };
        var reader = new SuiZkLoginNativeIssuerReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("https://accounts.google.com", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("https://appleid.apple.com", next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "name", "https://accounts.google.com", ["SuiZkLoginIssuer", "SuiZkLoginActiveKeyCount", "SuiZkLoginAuthenticatorDigest"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var issuer = query.Result.Single();
        Assert.AreEqual("https://accounts.google.com", issuer.NativeKey);
        Assert.AreEqual("https://accounts.google.com", issuer.Fields["SuiZkLoginIssuer"]);
        Assert.IsTrue((int)issuer.Fields["SuiZkLoginActiveKeyCount"] > 0);
        Assert.IsTrue(((string)issuer.Fields["SuiZkLoginAuthenticatorDigest"]).Length is 43 or 44);
        Assert.IsFalse(issuer.Fields.ContainsKey("SuiZkLoginMostRecentKeyEpoch"));

        var changed = new NativeConnection(connection) { ["issuers"] = "https://accounts.google.com" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }
}
