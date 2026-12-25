using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NeoProvider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

/// <summary>Trusted shell command: counts, or copies, the MongoDB records replication has never sent to one target.
/// One bounded page a run, resumed from the printed cursor. Credentials come only from host DNA. No HTTP or background
/// host is started.</summary>
internal static class ReplicaBackfillCommand
{
    internal sealed record Request(Guid OperatorId, string SourceStoreIdentity, string TargetProvider,
        string TargetStoreIdentity, DateTime WrittenBeforeUtc, bool Apply, int Limit, int RecordsPerSecond, Guid After, Guid[] ConfirmedIds = null);

    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length != 2 || Environment.GetEnvironmentVariable("OASIS_SANDBOX") != "true")
                throw new InvalidOperationException("Explicit demo shell context required.");
            var request = JsonSerializer.Deserialize<Request>(await System.IO.File.ReadAllBytesAsync(Path.GetFullPath(args[1])),
                new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
                ?? throw new InvalidDataException("A backfill request is required.");
            var dna = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(Environment.GetEnvironmentVariable("OASIS_DNA_JSON")
                ?? throw new InvalidOperationException("Configured DNA required."));
            var report = await ExecuteAsync(dna, request);
            Console.WriteLine(JsonSerializer.Serialize(report));
            return report.Failed.Count == 0 ? 0 : 1;
        }
        catch (Exception)
        {
            // Native exception text can contain configured credentials or payload.
            Console.Error.WriteLine("COSMIC_REPLICA_BACKFILL_FAILED: rerun from the last printed cursor.");
            return 1;
        }
    }

    internal static async Task<ReplicaBackfillReport> ExecuteAsync(OASISDNA dna, Request request)
    {
        // Not cleared by review (RC-11 to RC-14): copying stays off everywhere until it is.
        if (request.Apply)
            throw new InvalidOperationException("The replica backfill is not ready to apply; only a dry run is allowed.");
        if (request.RecordsPerSecond is < 1 or > 50)
            throw new ArgumentException("A rate of 1 to 50 records a second is required.");
        var targetType = ReplicaBaselineRepairCommand.TargetProfile(request.TargetProvider);
        ReplicaBaselineRepairCommand.ValidateRoute(ProviderType.MongoDBOASIS, targetType);
        var settings = dna?.OASIS?.StorageProviders ?? throw new InvalidOperationException("Configured providers required.");
        var targetIdentity = targetType == ProviderType.Neo4jOASIS
            ? ReplicaBaselineRepairCommand.NeoStoreIdentity(settings.Neo4jOASIS.ConnectionString, settings.Neo4jOASIS.Username)
            : ReplicaBaselineRepairCommand.SqliteStoreIdentity(settings.SQLLiteDBOASIS.ConnectionString);
        if (ReplicaBaselineRepairCommand.StoreIdentity(settings.MongoDBOASIS.ConnectionString, settings.MongoDBOASIS.DBName)
                != request.SourceStoreIdentity || targetIdentity != request.TargetStoreIdentity)
            throw new InvalidOperationException("Configured endpoints differ from the reviewed request.");

        var source = new MongoDBOASIS(settings.MongoDBOASIS.ConnectionString, settings.MongoDBOASIS.DBName);
        IOASISStorageProvider target = targetType == ProviderType.Neo4jOASIS
            ? new NeoProvider(settings.Neo4jOASIS.ConnectionString, settings.Neo4jOASIS.Username, settings.Neo4jOASIS.Password)
            : new SQLLiteDBOASIS(new SqliteConnectionStringBuilder(settings.SQLLiteDBOASIS.ConnectionString)
                { Mode = SqliteOpenMode.ReadWrite }.ToString());
        try
        {
            var activated = await source.ActivateProviderAsync();
            var receiving = await target.ActivateProviderAsync();
            if (activated.IsError || activated.IsWarning || receiving.IsError || receiving.IsWarning)
                throw new InvalidOperationException("Provider activation failed.");
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            var undelivered = await source.ReadUndeliveredRecordsAsync(deadline.Token);
            return await ReplicaBackfill.RunAsync(new ReplicaBackfillOptions(request.OperatorId,
                    "hyperdrive-source:" + ProviderType.MongoDBOASIS, ProviderType.MongoDBOASIS, targetType,
                    request.WrittenBeforeUtc, request.Apply, request.Limit,
                    TimeSpan.FromSeconds(1d / request.RecordsPerSecond), request.After, request.ConfirmedIds),
                source.ReadHolonIdsAfterAsync, source, target, deadline.Token,
                undelivered.Awaiting, undelivered.Refused,
                (id, version, token) => source.RetireEnrolledAsync(id, version, request.OperatorId, token));
        }
        finally
        {
            try { await source.DeActivateProviderAsync(); }
            finally { await target.DeActivateProviderAsync(); }
        }
    }
}
