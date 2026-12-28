using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

// Every database here is the throwaway file this test instance creates.
public partial class SQLLiteDBOASISIntegrationTests
{
    [Fact]
    public async Task HolonPurgeRemovesEveryCopyKeepsOtherQueuedRecordsAndRefusesTheIdAgain()
    {
        const string secret = "purge-secret-content";
        using var provider = new SQLLiteDBOASIS(TestConnectionString);
        (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        var child = new Holon { Id = Guid.NewGuid(), Name = "purge-kept-child" };
        var root = new Holon { Id = Guid.NewGuid(), Name = secret, Children = new List<IHolon> { child } };
        var written = await provider.ExecuteReplicatingHolonWriteAsync(OutboxCreate(root),
            new HolonReplicationEnrollment("source", new[] { "target" }), CancellationToken.None);
        written.IsError.Should().BeFalse(written.Message);
        root.Description = secret;
        (await provider.SaveHolonAsync((IHolon)root, saveChildren: false)).IsError.Should().BeFalse();

        var subject = await provider.GetPurgeSubjectAsync(root.Id, CancellationToken.None);
        subject.Exists.Should().BeTrue();
        var outcome = await provider.PurgeHolonAsync(root.Id, CancellationToken.None);

        outcome.State.Should().Be(HolonPurgeStoreState.Purged, outcome.Message);
        outcome.VersionsRemoved.Should().Be(subject.VersionCount);
        outcome.Message.Should().NotContain(secret);
        TextValues(TestConnectionString).Should().NotContain(value => value.Contains(secret));
        var queued = TextValues(TestConnectionString, "SELECT PayloadJson FROM CosmicHolonOutbox").Single();
        CommittedHolonReplicaPayload.Read(queued).Roots.Select(record => record.Id).Should().Equal(child.Id);
        TextValues(TestConnectionString, "SELECT HolonId FROM CosmicPurgedHolon").Should().Equal(root.Id.ToString("D"));
        (await provider.GetPurgeSubjectAsync(root.Id, CancellationToken.None)).Exists.Should().BeFalse();

        var again = await provider.SaveHolonAsync((IHolon)new Holon { Id = root.Id, Name = secret }, saveChildren: false);
        again.IsError.Should().BeTrue();
        TextValues(TestConnectionString).Should().NotContain(value => value.Contains(secret));
        (await provider.PurgeHolonAsync(root.Id, CancellationToken.None)).State.Should().Be(HolonPurgeStoreState.NothingToPurge);
    }

    [Fact]
    public async Task HolonPurgeMarkerStopsAStoreThatWasOffFromApplyingTheReplica()
    {
        const string secret = "purge-replica-secret";
        using var source = new SQLLiteDBOASIS(TestConnectionString);
        (await source.ActivateProviderAsync()).IsError.Should().BeFalse();
        var record = new Holon { Id = Guid.NewGuid(), Name = secret };
        (await source.ExecuteReplicatingHolonWriteAsync(OutboxCreate(record),
            new HolonReplicationEnrollment("source", new[] { "target" }), CancellationToken.None)).IsError.Should().BeFalse();
        var delivery = CommittedHolonReplicaPayload.Read(TextValues(TestConnectionString, "SELECT PayloadJson FROM CosmicHolonOutbox").Single());

        var targetConnection = $"Data Source={_databasePath}.purge-target;Pooling=False";
        try
        {
            using var target = new SQLLiteDBOASIS(targetConnection);
            (await target.ActivateProviderAsync()).IsError.Should().BeFalse();
            (await target.PurgeHolonAsync(record.Id, CancellationToken.None)).State.Should().Be(HolonPurgeStoreState.NothingToPurge);

            var applied = await target.ApplyCommittedHolonReplicaAsync(delivery);

            applied.IsError.Should().BeTrue();
            (applied.Message + applied.Exception).Should().Contain("COSMIC_HOLON_PURGED");
            TextValues(targetConnection).Should().NotContain(value => value.Contains(secret));
        }
        finally { File.Delete(_databasePath + ".purge-target"); }
    }

    private static List<string> TextValues(string connectionString, string? query = null)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        var queries = new List<string>();
        if (query != null) queries.Add(query);
        else
        {
            using var tables = connection.CreateCommand();
            tables.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
            using var names = tables.ExecuteReader();
            while (names.Read()) queries.Add("SELECT * FROM \"" + names.GetString(0) + "\"");
        }
        var values = new List<string>();
        foreach (var sql in queries)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var rows = command.ExecuteReader();
            while (rows.Read())
                for (var column = 0; column < rows.FieldCount; column++)
                    if (!rows.IsDBNull(column)) values.Add(Convert.ToString(rows.GetValue(column))!);
        }
        return values;
    }
}
