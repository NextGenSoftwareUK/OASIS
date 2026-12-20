using System;
using System.IO;
using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// ServerFiles confines the managers on a shared host. These run the real class against real folders and use only its
/// public surface, so they also run in the lightweight ONODE.Core.Tests project that the coverage job measures.
/// </summary>
[Collection("OASIS singletons")]
public sealed class ServerFilesModeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "serverfiles-mode-" + Guid.NewGuid().ToString("N"));

    public ServerFilesModeTests() => SetLocal();

    public void Dispose()
    {
        SetLocal();
        Environment.SetEnvironmentVariable("OASIS_DATA_PATH", null);
        Environment.SetEnvironmentVariable("OASIS_SERVER_ID", null);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private static void SetLocal() =>
        typeof(ServerFiles).GetField("_root", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);

    [Fact]
    public void LocalModeAllowsAnyPathAndAnyCommand()
    {
        ServerFiles.IsServer.Should().BeFalse();
        ServerFiles.CanUse("relative/or/anything").Should().BeTrue();
        ServerFiles.Check("x").Should().Be("x");
        ServerFiles.Command("whoami").Should().Be("whoami");
        ServerFiles.TempFolder().Should().Be(Path.GetTempPath());
    }

    [Fact]
    public void ServerModeOnlyAllowsItsOwnRandomFoldersAndNeverStartsPrograms()
    {
        ServerFiles.UseServerMode(Path.Combine(_root, "server"));
        ServerFiles.IsServer.Should().BeTrue();

        string mine = ServerFiles.TempFolder();
        Directory.Exists(mine).Should().BeTrue();
        ServerFiles.CanUse(Path.Combine(mine, "a", "b.txt")).Should().BeTrue();
        ServerFiles.Check(mine).Should().Be(mine);

        ServerFiles.CanUse(Path.Combine(_root, "server")).Should().BeFalse("the root would expose every request's files");
        ServerFiles.CanUse(Path.Combine(_root, "elsewhere")).Should().BeFalse();
        ServerFiles.CanUse("relative").Should().BeFalse();
        ServerFiles.CanUse("").Should().BeFalse();
        ServerFiles.CanUse(null!).Should().BeFalse();
        Action check = () => ServerFiles.Check(Path.Combine(_root, "elsewhere"));
        check.Should().Throw<UnauthorizedAccessException>();
        Action command = () => ServerFiles.Command("whoami");
        command.Should().Throw<UnauthorizedAccessException>().WithMessage("*does not start programs*");
    }

    [Fact]
    public void StartingAgainClearsLeftoversOfTheSameRoot()
    {
        string root = Path.Combine(_root, "server");
        ServerFiles.UseServerMode(root);
        string leftover = Path.Combine(ServerFiles.TempFolder(), "crash.txt");
        File.WriteAllText(leftover, "x");

        ServerFiles.UseServerMode(root);

        File.Exists(leftover).Should().BeFalse();
        Directory.Exists(root).Should().BeTrue();
    }

    [Fact]
    public void ARootInsideAProtectedDataPathIsRefusedAndNothingIsDeleted()
    {
        string data = Path.Combine(_root, "data");
        string insideData = Path.Combine(data, "oasis-server");
        Directory.CreateDirectory(insideData);
        string package = Path.Combine(insideData, "keep.oapp");
        File.WriteAllText(package, "live package");
        Environment.SetEnvironmentVariable("OASIS_DATA_PATH", data);

        Action start = () => ServerFiles.UseServerMode(insideData);

        start.Should().Throw<InvalidOperationException>().WithMessage("*must not be inside the data path*");
        File.Exists(package).Should().BeTrue();
        ServerFiles.IsServer.Should().BeFalse();
        Action sameFolder = () => ServerFiles.UseServerMode(data);
        sameFolder.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ADefaultRootIsNamedByTheHostIdAndSitsInTheSystemTempFolder()
    {
        string id = "serverfiles-test-" + Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable("OASIS_SERVER_ID", id + "/bad:name");
        string expected = Path.Combine(Path.GetTempPath(), "oasis-server", id + "_bad_name");
        try
        {
            ServerFiles.UseServerMode();

            ServerFiles.IsServer.Should().BeTrue();
            ServerFiles.CanUse(Path.Combine(ServerFiles.TempFolder(), "f")).Should().BeTrue();
            Directory.Exists(expected).Should().BeTrue();
        }
        finally
        {
            SetLocal();
            if (Directory.Exists(expected)) Directory.Delete(expected, true);
        }
    }
}
