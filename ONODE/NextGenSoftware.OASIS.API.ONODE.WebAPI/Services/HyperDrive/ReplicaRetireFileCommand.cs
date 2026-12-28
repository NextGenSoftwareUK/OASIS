using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

/// <summary>Trusted shell command: stops new writes queueing for one replica file that is gone for good. With no id it
/// lists the approvals; with an id it shows that one and changes nothing unless --apply and an operator id are given.
/// No delivery is changed or removed. Credentials come only from host DNA. No HTTP or background host is started.</summary>
internal static class ReplicaRetireFileCommand
{
    private const string Usage = "Usage: --cosmic-retire-replica-file [<approval id> [--apply <operator id>]].";

    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            var apply = args.Length == 4 && args[2] == "--apply";
            var operatorId = Guid.Empty;
            if (!(args.Length is 1 or 2 || apply && Guid.TryParse(args[3], out operatorId) && operatorId != Guid.Empty))
                throw new InvalidOperationException(Usage);
            var dna = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(Environment.GetEnvironmentVariable("OASIS_DNA_JSON")
                ?? throw new InvalidOperationException("Configured DNA required."));
            var settings = dna?.OASIS?.StorageProviders?.MongoDBOASIS
                ?? throw new InvalidOperationException("A configured MongoDB provider is required.");
            var mongo = new MongoDBOASIS(settings.ConnectionString, settings.DBName);
            try
            {
                var activated = await mongo.ActivateProviderAsync();
                if (activated.IsError || activated.IsWarning) throw new InvalidOperationException("Source activation failed.");
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                if (apply)
                {
                    var retired = await mongo.RetireReplicaFileAsync(args[1], operatorId, DateTime.UtcNow, deadline.Token);
                    Console.WriteLine(JsonSerializer.Serialize(new { success = true, applied = true, approval = retired }));
                    return 0;
                }
                var all = await mongo.ReadReplicaFileApprovalsAsync(deadline.Token);
                var shown = args.Length == 1 ? all : all.Where(value => value.Id == args[1]).ToList();
                if (args.Length == 2 && shown.Count == 0) throw new InvalidOperationException("There is no such approval.");
                Console.WriteLine(JsonSerializer.Serialize(new { success = true, applied = false, approvals = shown }));
                return 0;
            }
            finally { await mongo.DeActivateProviderAsync(); }
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine("COSMIC_REPLICA_FILE_RETIRE_REFUSED: " + error.Message + " Nothing was changed.");
            return 1;
        }
        catch (Exception)
        {
            // Native exception text can contain configured credentials or payload.
            Console.Error.WriteLine("COSMIC_REPLICA_FILE_RETIRE_FAILED: native call failed; run the dry run again before any retry.");
            return 1;
        }
    }
}
