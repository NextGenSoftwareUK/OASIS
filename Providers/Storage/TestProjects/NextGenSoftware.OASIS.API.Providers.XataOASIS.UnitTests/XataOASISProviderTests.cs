using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Common;
using Provider = global::NextGenSoftware.OASIS.API.Providers.XataOASIS.XataOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS.UnitTests;

/// <summary>Offline contract of XataOASIS: nothing here connects to a server.</summary>
[TestClass]
public class XataOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://xata.invalid/db/other:main", "key");
        Assert.AreEqual("XataOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.XataOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    /// <summary>A caller may treat an avatar as absent only when Xata answered 404. A failed call must not look the same.</summary>
    [TestMethod]
    [DataRow(404, true)]
    [DataRow(503, false)]
    public async Task OnlyAMissingAvatarIsReportedAsNotFound(int status, bool notFound)
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        string url = $"http://127.0.0.1:{((System.Net.IPEndPoint)probe.LocalEndpoint).Port}/";
        probe.Stop();
        using var listener = new System.Net.HttpListener();
        listener.Prefixes.Add(url);
        listener.Start();
        var answered = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            context.Response.StatusCode = status;
            context.Response.Close();
        });

        var result = await new Provider(url + "db/oasis:main", "key").LoadAvatarAsync(Guid.NewGuid());

        await answered;
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(notFound, result.ErrorCode == OASISResultErrorCodes.RecordNotFound);
    }
}
