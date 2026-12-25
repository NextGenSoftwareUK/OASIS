using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MinIOOASIS.UnitTests;

/// <summary>Configuration refusals and the provider-key soft delete. Signed: Tess (Claude).</summary>
[TestClass]
public class MinIOOASISConfigurationTests
{
    [DataTestMethod]
    [DataRow("not a url", false)]
    [DataRow("ftp://minio.example.invalid", false)]
    [DataRow("http://user:secret@minio.example.invalid", false)]
    [DataRow("http://minio.example.invalid/?a=1", false)]
    [DataRow("http://minio.example.invalid/#part", false)]
    [DataRow("http://minio.example.invalid", true)]
    [DataRow("https://minio.example.invalid", false)]
    public void An_endpoint_that_is_not_explicit_is_refused(string endpoint, bool useSsl)
        => Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS(endpoint, "access", "secret", "bucket", useSsl));

    [DataTestMethod]
    [DataRow("", "secret", "bucket")]
    [DataRow("access", "", "bucket")]
    [DataRow("access", "secret", "")]
    public void Blank_credentials_or_bucket_are_refused(string access, string secret, string bucket)
        => Assert.ThrowsException<ArgumentException>(() => new MinIOOASIS("http://minio.example.invalid", access, secret, bucket));

    [TestMethod]
    public void A_matching_https_endpoint_is_accepted()
    {
        using var provider = new MinIOOASIS("https://minio.example.invalid", "access", "secret", "bucket", true);
        Assert.AreEqual("MinIOOASIS", provider.ProviderName);
    }

    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task Soft_delete_by_provider_key_acknowledges_only_an_existing_holon(bool synchronous)
    {
        using var client = new ControlledS3Client();
        using var provider = new MinIOOASIS(client, "synthetic", () => new byte[32]);
        var id = Guid.NewGuid();
        var saved = await provider.SaveHolonAsync(new Holon { Id = id, Name = "keyed" }, saveChildren: false);
        Assert.IsFalse(saved.IsError, saved.Message);

        var deleted = synchronous ? provider.DeleteHolonSoft(id.ToString()) : await provider.DeleteHolonSoftAsync(id.ToString());
        Assert.IsFalse(deleted.IsError, deleted.Message);
        Assert.IsTrue(deleted.Result);

        var missing = await provider.DeleteHolonSoftAsync(Guid.NewGuid().ToString());
        Assert.IsTrue(missing.IsError);
        Assert.IsFalse(missing.Result);
    }
}
