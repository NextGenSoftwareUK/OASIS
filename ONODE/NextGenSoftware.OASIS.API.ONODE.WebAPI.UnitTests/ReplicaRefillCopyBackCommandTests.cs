using System.Text.Json;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

/// <summary>What the copy-back command refuses before it opens any store. The copy itself is proven against real
/// stores in the integration tests.</summary>
public sealed class ReplicaRefillCopyBackCommandTests
{
    private const string Mongo = "mongodb://localhost:1";

    private static ReplicaRefillCopyBackCommand.Request Request(string source, string target)
        => new(Guid.NewGuid(), source, target, false, 10, 1, Guid.Empty);

    private static OASISDNA Dna(string file) => new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            StorageProviders = new StorageProviderSettings
            {
                MongoDBOASIS = new MongoDBOASISProviderSettings { ConnectionString = Mongo, DBName = "reviewed" },
                SQLLiteDBOASIS = new SQLLiteDBOASISSettings { ConnectionString = $"Data Source={file}" }
            }
        }
    };

    private static async Task<int> RunWithRequest(string content)
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, content);
            return await ReplicaRefillCopyBackCommand.RunAsync(["--cosmic-refill-copy-back", path]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task FailsWithoutExactlyOneRequestFile()
    {
        Assert.Equal(1, await ReplicaRefillCopyBackCommand.RunAsync(["--cosmic-refill-copy-back"]));
        Assert.Equal(1, await ReplicaRefillCopyBackCommand.RunAsync(["--cosmic-refill-copy-back", "one", "two"]));
    }

    [Fact]
    public async Task FailsOnAMissingEmptyOrUnreadableRequest()
    {
        var absent = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Assert.Equal(1, await ReplicaRefillCopyBackCommand.RunAsync(["--cosmic-refill-copy-back", absent]));
        Assert.Equal(1, await RunWithRequest("null"));
        Assert.Equal(1, await RunWithRequest("not json"));
        Assert.Equal(1, await RunWithRequest("{\"Force\":true}"));
    }

    [Fact]
    public void TheRequestShapeRefusesUnknownFields()
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReplicaRefillCopyBackCommand.Request>(
            "{\"Force\":true}", new JsonSerializerOptions
            { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow }));

    [Fact]
    public async Task RequiresConfiguredProviders()
        => await Assert.ThrowsAsync<InvalidOperationException>(
            () => ReplicaRefillCopyBackCommand.ExecuteAsync(null!, Request("a", "b")));

    [Fact]
    public async Task NeverProvisionsAMissingSqliteFile()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".db");
        var source = ReplicaBaselineRepairCommand.StoreIdentity(Mongo, "reviewed");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ReplicaRefillCopyBackCommand.ExecuteAsync(Dna(file), Request(source, "sqlite-store:none")));

        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task RefusesEndpointsThatDifferFromTheReviewedRequest()
    {
        var file = Path.GetTempFileName();
        try
        {
            var source = ReplicaBaselineRepairCommand.StoreIdentity(Mongo, "reviewed");
            var target = ReplicaBaselineRepairCommand.SqliteStoreIdentity($"Data Source={file}");
            var other = ReplicaBaselineRepairCommand.StoreIdentity(Mongo, "another");

            foreach (var request in new[] { Request(other, target), Request(source, "sqlite-store:other") })
                Assert.Contains("differ", (await Assert.ThrowsAsync<InvalidOperationException>(
                    () => ReplicaRefillCopyBackCommand.ExecuteAsync(Dna(file), request))).Message);
        }
        finally { File.Delete(file); }
    }
}
