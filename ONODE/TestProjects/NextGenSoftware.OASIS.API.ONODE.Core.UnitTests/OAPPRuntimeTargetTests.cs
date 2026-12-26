using System;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using NextGenSoftware.OASIS.API.ONODE.Core.Objects;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

public sealed class OAPPRuntimeTargetTests
{
    internal static byte[] Package(Guid id, int count = 1, string file = "OAPPDNA.json")
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
        {
            for (int i = 0; i < count; i++)
            {
                using var entry = zip.CreateEntry(file).Open();
                JsonSerializer.Serialize(entry, new { Id = id, Name = "forms", Description = "sample" });
            }
        }
        return bytes.ToArray();
    }

    [Fact]
    public void RegistrationBindsOnePublishedPackageAndKeepsTheTargetIdentity()
    {
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var queued = OAPPRuntimeTarget.Queue(id, owner, 1);
        var running = queued.Start();
        var bytes = Package(id);
        var done = running.Register(bytes, id, "forms", "sample");
        Assert.Equal("queued", queued.Status);
        Assert.Equal("running", running.Status);
        Assert.Equal("done", done.Status);
        Assert.Equal(queued.Id, done.Id);
        Assert.Equal(owner, done.OwnerId);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), done.PackageSha256);
        Assert.Throws<InvalidOperationException>(() => done.Fail());
        Assert.Throws<InvalidOperationException>(() => running.Start());
        Assert.Throws<InvalidOperationException>(() => queued.Register(bytes, id, "forms", "sample"));
    }

    [Fact]
    public void OnlyConsistentRegistrationsMayBeReadOrResumed()
    {
        var id = Guid.NewGuid();
        var queued = OAPPRuntimeTarget.Queue(id, Guid.NewGuid(), 1);
        var running = queued.Start();
        var failed = running.Fail();
        var done = running.Register(Package(id), id, "forms", "sample");
        static string Encode(OAPPRuntimeTarget row) => System.Text.Json.JsonSerializer.Serialize(row);
        foreach (var row in new[] { queued, running, failed, done })
            Assert.Equal(row, OAPPRuntimeTarget.FromStorage(Encode(row)));
        foreach (var row in new[] { queued with { VersionSequence = 0 }, running with { ErrorCode = "OTHER" },
            failed with { ErrorCode = null }, failed with { PackageSha256 = done.PackageSha256 },
            done with { ErrorCode = "OTHER" }, done with { PackageSha256 = new string('z', 64) } })
            Assert.Throws<InvalidDataException>(() => OAPPRuntimeTarget.FromStorage(Encode(row)));
        Assert.Throws<InvalidDataException>(() =>
            OAPPRuntimeTarget.FromStorage(Encode(done).Replace(OAPPRuntimeTarget.RuntimeName, "unknown")));
    }

    [Fact]
    public void InvalidOrAmbiguousPackagesCannotBeRegistered()
    {
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => OAPPRuntimeTarget.Queue(id, Guid.Empty, 1));
        Assert.Throws<ArgumentException>(() => OAPPRuntimeTarget.Queue(id, owner, 0));
        var running = OAPPRuntimeTarget.Queue(id, owner, 1).Start();
        foreach (var bytes in new[] { Package(Guid.NewGuid()), Package(id, 2), Package(id, 1, "../OAPPDNA.json"), Array.Empty<byte>() })
            Assert.Throws<InvalidDataException>(() => running.Register(bytes, id, "forms", "sample"));
        var failed = running.Fail();
        Assert.Equal("failed", failed.Status);
        Assert.Null(failed.PackageSha256);
        Assert.Throws<InvalidOperationException>(() => failed.Register(Package(id), id, "forms", "sample"));
    }
}
