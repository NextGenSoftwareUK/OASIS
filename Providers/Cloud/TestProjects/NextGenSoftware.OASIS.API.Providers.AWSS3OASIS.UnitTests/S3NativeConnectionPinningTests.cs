using System;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.AWSS3OASIS;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.UnitTests;

/// <summary>A caller's S3-compatible endpoint is reached only at addresses the native connection guard resolved and checked.</summary>
[TestClass, DoNotParallelize]
public class S3NativeConnectionPinningTests
{
    private static NativeConnection Connection(string endpoint) => new()
    {
        ["endpoint"] = endpoint, ["accessKeyId"] = "probe", ["secretAccessKey"] = "probe-secret", ["buckets"] = "probe-bucket"
    };

    private static AWSS3OASIS Reader(AmazonS3Client unused) =>
        new(unused, "oasis", () => throw new InvalidOperationException("Native import must not use an OASIS key."));

    private static AmazonS3Client Unused() => new(new AnonymousAWSCredentials(), new AmazonS3Config
    {
        ServiceURL = "http://127.0.0.1:9", MaxErrorRetry = 0
    });

    [TestMethod]
    public async Task TheClientConnectsToTheAddressTheGuardResolved()
    {
        using var probe = NativeConnectionProbe.ResolvingToListener();
        using var unused = Unused();
        using var reader = Reader(unused);

        var result = await reader.ReadNativeRecordsAsync("probe-bucket", null, 5, Connection($"http://{probe.Host}:{probe.Port}/"));

        Assert.IsTrue(result.IsError, "The probe listener answers nothing an S3 service would.");
        Assert.IsTrue(await probe.ConnectionsAfterSettlingAsync() > 0,
            "The connection must go to the address the guard resolved, not to a second lookup of the name.");
    }

    [TestMethod]
    public async Task ANameThatResolvesPublicThenLoopbackIsRefusedAtConnectTime()
    {
        using var probe = NativeConnectionProbe.PublicThenLoopback();
        using var unused = Unused();
        using var reader = Reader(unused);

        var result = await reader.ReadNativeRecordsAsync("probe-bucket", null, 5, Connection($"https://{probe.Host}:{probe.Port}/"));

        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode, result.Message);
        Assert.IsTrue(probe.Lookups.Count >= 2, "The connection must resolve the name through the guard again.");
        Assert.AreEqual(0, probe.Connections);
    }
}
