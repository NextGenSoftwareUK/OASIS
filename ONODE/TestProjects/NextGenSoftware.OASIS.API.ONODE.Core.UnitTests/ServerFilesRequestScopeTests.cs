using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>On a server the managers may use only the folders the current request made.</summary>
[Collection("OASIS singletons")]
public sealed class ServerFilesRequestScopeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "serverfiles-scope-test-" + Guid.NewGuid().ToString("N"));

    public ServerFilesRequestScopeTests() => ServerFiles.UseServerMode(_root);

    public void Dispose()
    {
        ServerFiles.ResetToDefault();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public void AFolderNobodyMadeIsNeverUsedEvenWhenItsNameLooksRight()
    {
        string neverMade = Path.Combine(_root, Guid.NewGuid().ToString("N"), "x.txt");

        ServerFiles.CanUse(neverMade).Should().BeFalse();
    }

    [Fact]
    public void ARequestUsesOnlyTheFoldersItMade()
    {
        string first;
        using (ServerFiles.BeginRequest())
        {
            first = ServerFiles.TempFolder();
            ServerFiles.CanUse(Path.Combine(first, "a.txt")).Should().BeTrue();
        }

        using (ServerFiles.BeginRequest())
        {
            string second = ServerFiles.TempFolder();
            ServerFiles.CanUse(Path.Combine(second, "a.txt")).Should().BeTrue();
            ServerFiles.CanUse(Path.Combine(first, "a.txt")).Should().BeFalse("another request's folder");
        }
    }

    [Fact]
    public async Task TwoRequestsAtTheSameTimeCannotUseEachOthersFolders()
    {
        string a = null!, b = null!;
        var madeA = new TaskCompletionSource();
        var madeB = new TaskCompletionSource();
        var seesOther = await Task.WhenAll(
            Task.Run(async () => { using (ServerFiles.BeginRequest()) { a = ServerFiles.TempFolder(); madeA.SetResult(); await madeB.Task; return ServerFiles.CanUse(Path.Combine(b, "x")); } }),
            Task.Run(async () => { using (ServerFiles.BeginRequest()) { b = ServerFiles.TempFolder(); madeB.SetResult(); await madeA.Task; return ServerFiles.CanUse(Path.Combine(a, "x")); } }));

        seesOther.Should().AllBeEquivalentTo(false);
    }
}
