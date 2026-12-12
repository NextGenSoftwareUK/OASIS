using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using Oci.Common;
using Oci.Common.Auth;
using Oci.ObjectstorageService;

namespace NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS.IntegrationTests;

/// <summary>A real OCI client (generated key) pointed at a closed local port: a save must report the error, never success.</summary>
[TestClass]
public class OracleObjectStorageIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Save_against_an_unreachable_endpoint_reports_an_error()
    {
        using var rsa = RSA.Create(2048);
        var pemPath = Path.Combine(Path.GetTempPath(), "oasis-oci-it-" + Guid.NewGuid() + ".pem");
        File.WriteAllText(pemPath, rsa.ExportPkcs8PrivateKeyPem());
        try {
        var auth = new SimpleAuthenticationDetailsProvider
        {
            TenantId = "ocid1.tenancy.oc1..aaaaaaaaexample", UserId = "ocid1.user.oc1..aaaaaaaaexample",
            Fingerprint = "00:11:22:33:44:55:66:77:88:99:aa:bb:cc:dd:ee:ff", Region = Region.US_ASHBURN_1,
            PrivateKeySupplier = new FilePrivateKeySupplier(pemPath, null)
        };
        var client = new ObjectStorageClient(auth);
        client.SetEndpoint("http://127.0.0.1:1");
        var key = RandomNumberGenerator.GetBytes(32);
        using var provider = new OracleObjectStorageOASIS(client, "ns", "bucket", () => key, ownsClient: true);
        var activated = await provider.ActivateProviderAsync();
        var holon = new Holon { Name = "oci-integration" };
        bool failed = activated.IsError;
        if (!failed) failed = (await provider.SaveHolonAsync(holon)).IsError;
        Assert.IsTrue(failed, "An unreachable OCI endpoint must surface as an error.");
        } finally { File.Delete(pemPath); }
    }
}
