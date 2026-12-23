using System.Text.Json;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.KeyRotation;

internal static class ExitCodes
{
    internal const int Clean = 0;
    internal const int Problems = 1;
    internal const int InvalidArguments = 2;
    internal const int Incomplete = 3;
}

/// <summary>
/// The tool's entry point: parse options, load the DNA, read the keys, open the store, run, print counts.
/// Every dependency on the environment is passed in so tests run the same code.
/// </summary>
internal static class KeyRotationCli
{
    /// <summary>Opens the store for the key set from the DNA's MongoDBOASIS settings.</summary>
    internal static IRotationStore OpenMongoStore(OASISDNA dna, KeySet keySet)
    {
        var mongo = dna.OASIS.StorageProviders.MongoDBOASIS;
        return new MongoAvatarRotationStore(new MongoDbContext(mongo.ConnectionString, mongo.DBName), keySet);
    }

    internal static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, Func<string, string?> environment,
        ISecretPrompt prompt, Func<OASISDNA, KeySet, IRotationStore> openStore, CancellationToken cancellationToken = default)
    {
        var (options, errorCode, error) = RotationOptions.Parse(args, File.Exists);

        if (options == null)
            return Fail(output, ExitCodes.InvalidArguments, errorCode!, error!);

        if (options.Help)
        {
            output.WriteLine(RotationOptions.Usage);
            return ExitCodes.Clean;
        }

        OASISDNA? dna = LoadDna(options.DnaPath!);

        if (dna == null)
            return Fail(output, ExitCodes.InvalidArguments, "DNA_INVALID", "The DNA file could not be read as OASIS DNA.");

        EncryptionSettings? section = KeySets.Section(dna, options.KeySet);

        if (section == null)
            return Fail(output, ExitCodes.InvalidArguments, "KEY_SET_MISSING", $"The DNA has no Security.{options.KeySet} block.");

        var mongo = dna.OASIS?.StorageProviders?.MongoDBOASIS;

        if (string.IsNullOrWhiteSpace(mongo?.ConnectionString) || string.IsNullOrWhiteSpace(mongo.DBName))
            return Fail(output, ExitCodes.InvalidArguments, "MONGO_SETTINGS_MISSING", "The DNA has no StorageProviders.MongoDBOASIS ConnectionString and DBName.");

        var (keys, keyErrorCode, keyError) = KeyMaterial.Read(options, environment, prompt);

        if (keys == null)
            return Fail(output, ExitCodes.InvalidArguments, keyErrorCode!, keyError!);

        (BackupHeader Header, IReadOnlyList<BackupEntry> Entries)? backupToRestore = null;

        if (options.IsRollback)
        {
            try
            {
                backupToRestore = BackupReader.Read(options.RollbackPath!);
            }
            catch (Exception cause) when (cause is InvalidDataException or JsonException or IOException)
            {
                return Fail(output, ExitCodes.InvalidArguments, "BACKUP_INVALID", "The backup file could not be read: " + cause.GetType().Name + ".");
            }

            if (backupToRestore.Value.Header.KeySet != options.KeySet)
                return Fail(output, ExitCodes.InvalidArguments, "BACKUP_KEY_SET_MISMATCH", "The backup was made for a different --key-set.");
        }

        var engine = new RotationEngine(options.KeySet, KeySets.WithKey(section, keys.OldKey),
            keys.NewKey == null ? null : KeySets.WithKey(section, keys.NewKey));

        try
        {
            await using IRotationStore store = openStore(dna, options.KeySet);
            RotationReport report;

            if (backupToRestore is { } restore)
            {
                if (restore.Header.Store != store.Kind || restore.Header.Target != store.Target)
                    return Fail(output, ExitCodes.InvalidArguments, "BACKUP_TARGET_MISMATCH", "The backup was made for a different database or collection.");

                report = await engine.RollbackAsync(store, restore.Entries, options.Execute, cancellationToken);
            }
            else if (options.Execute)
            {
                using BackupWriter backup = BackupWriter.Create(options.BackupPath!, new BackupHeader(BackupHeader.FormatName,
                    BackupHeader.CurrentVersion, options.KeySet, store.Kind, store.Target, DateTimeOffset.UtcNow));
                report = await engine.RotateAsync(store, options.BatchSize, options.MaxBatches, backup, cancellationToken);
            }
            else
            {
                report = await engine.RotateAsync(store, options.BatchSize, options.MaxBatches, null, cancellationToken);
            }

            report.DnaKeyMatches = keys.Match(section.Rijndael256Key);
            output.WriteLine(report.ToJson());
            return report.HasProblems ? ExitCodes.Problems : report.Complete ? ExitCodes.Clean : ExitCodes.Incomplete;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            // The exception text can quote values or endpoints; only its type is reported.
            return Fail(output, ExitCodes.Problems, "RUN_FAILED", "The run stopped with " + cause.GetType().Name + ". Already-written records are in the backup; run again to continue.");
        }
    }

    /// <summary>
    /// Reads exactly the named file with the deserializer OASISDNAManager.LoadDNA uses. LoadDNA itself is not used:
    /// it resolves a relative path against the application folder, and when that folder is not writable it switches
    /// to (and may first copy the DNA into) a per-user DNA file, so the tool could read a different deployment's
    /// settings than the operator named. It also sets process-wide DNA state the tool does not need.
    /// </summary>
    internal static OASISDNA? LoadDna(string path)
    {
        try
        {
            OASISDNA? dna = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(File.ReadAllText(Path.GetFullPath(path)));
            return dna?.OASIS == null ? null : dna;
        }
        catch (Exception cause) when (cause is Newtonsoft.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int Fail(TextWriter output, int exitCode, string code, string message)
    {
        output.WriteLine(JsonSerializer.Serialize(new { tool = "oasis-key-rotation", code, message }));
        return exitCode;
    }
}
