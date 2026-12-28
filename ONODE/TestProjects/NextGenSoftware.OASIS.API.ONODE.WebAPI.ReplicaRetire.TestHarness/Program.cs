using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

// Runs --cosmic-retire-replica-file end to end against a real MongoDB replica set (OASIS_OUTAGE_MONGO) and a real
// SQLite file: register the file as the delivery worker does, list, dry run, refuse while in use, then apply.
var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
    ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
var database = "retire_" + Guid.NewGuid().ToString("N");
var folder = Directory.CreateTempSubdirectory("retire-");
var mongo = new MongoDBOASIS(uri, database);
var file = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "replica.db")};Pooling=False");
var failures = 0;
void Check(string name, bool passed)
{
    Console.WriteLine($"RETIRE|{(passed ? "PASS" : "FAIL")}|{name}");
    if (!passed) failures++;
}
try
{
    Check("providers activate", !(await mongo.ActivateProviderAsync()).IsError && !(await file.ActivateProviderAsync()).IsError);
    var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings
            { MongoDBOASIS = new MongoDBOASISProviderSettings { ConnectionString = uri, DBName = database } } } };
    Environment.SetEnvironmentVariable("OASIS_DNA_JSON", Newtonsoft.Json.JsonConvert.SerializeObject(dna));
    var host = new ProviderManager(null, dna);
    host.RegisterProvider(mongo);
    host.RegisterProvider(file);
    var both = new[] { mongo.ProviderType, file.ProviderType }.ToList();
    host.IsAutoReplicationEnabled = true;
    host.SetAndReplaceAutoFailOverListForProviders(both);
    host.SetAndReplaceAutoReplicationListForProviders(both);
    using (var worker = new HolonReplicationDeliveryHostedService(
               NullLogger<HolonReplicationDeliveryHostedService>.Instance, () => host, () => true))
        await worker.DeliverAsync(CancellationToken.None);

    var listed = await mongo.ReadReplicaFileApprovalsAsync();
    Check("the file is registered", listed.Count == 1 && !listed[0].Retired);
    var id = listed[0].Id;
    Task<int> Run(params string[] more)
        => ReplicaRetireFileCommand.RunAsync(new[] { "--cosmic-retire-replica-file" }.Concat(more).ToArray());
    Check("the dry run succeeds", await Run(id) == 0);
    Check("the dry run changes nothing", !(await mongo.ReadReplicaFileApprovalsAsync())[0].Retired);
    Check("a file in use is refused", await Run(id, "--apply", Guid.NewGuid().ToString()) == 1);

    var approvals = new MongoClient(uri).GetDatabase(database).GetCollection<MongoDB.Bson.BsonDocument>("CosmicDestinationBinding");
    await approvals.UpdateOneAsync(new MongoDB.Bson.BsonDocument("_id", id),
        new MongoDB.Bson.BsonDocument("$set", new MongoDB.Bson.BsonDocument("LastSeenUtcTicks", 1L)));
    Check("an unused file is retired", await Run(id, "--apply", Guid.NewGuid().ToString()) == 0);
    var after = await mongo.ReadReplicaFileApprovalsAsync();
    Check("the approval is retired", after.Count == 1 && after[0].Retired);
}
finally
{
    await file.DeActivateProviderAsync();
    await mongo.DeActivateProviderAsync();
    folder.Delete(true);
    await new MongoClient(uri).DropDatabaseAsync(database);
}
return failures == 0 ? 0 : 1;
