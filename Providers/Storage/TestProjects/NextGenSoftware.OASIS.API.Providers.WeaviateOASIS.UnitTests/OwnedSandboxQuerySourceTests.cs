using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.UnitTests;

/// <summary>
/// The read-only sandbox source points at a fixed compose host that does not exist here, so activation must report an error
/// and leave the provider inactive. Signed: Tess (Claude).
/// </summary>
[TestClass]
public class OwnedSandboxQuerySourceTests
{
    [TestMethod]
    public async Task Activation_WithoutTheSandboxHost_IsAnErrorNotASuccess()
    {
        using var client = new HttpClient();
        var source = WeaviateQuerySource.ForOwnedSandboxQueries(client, new string('a', 64), Guid.NewGuid());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var result = await source.ActivateQuerySourceAsync(timeout.Token);
        Assert.IsTrue(result.IsError);
        Assert.IsFalse(result.Result);
        Assert.IsFalse(source.IsProviderActivated);
    }

    [TestMethod]
    public void Source_RequiresAReaderKeyAndAProbe()
    {
        using var client = new HttpClient();
        Assert.ThrowsException<ArgumentException>(() => WeaviateQuerySource.ForOwnedSandboxQueries(client, " ", Guid.NewGuid()));
        using var second = new HttpClient();
        Assert.ThrowsException<ArgumentException>(() => WeaviateQuerySource.ForOwnedSandboxQueries(second, "key", Guid.Empty));
    }
}
