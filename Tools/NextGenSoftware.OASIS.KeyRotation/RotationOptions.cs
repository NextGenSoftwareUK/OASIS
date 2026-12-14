namespace NextGenSoftware.OASIS.KeyRotation;

internal sealed class RotationOptions
{
    internal const string DefaultOldKeyVariable = "OASIS_ROTATION_OLD_KEY";
    internal const string DefaultNewKeyVariable = "OASIS_ROTATION_NEW_KEY";
    internal const int DefaultBatchSize = 100;
    internal const int MaxBatchSize = 1000;

    internal const string Usage = """
        Usage:
          NextGenSoftware.OASIS.KeyRotation --dna <OASIS_DNA.json> [--key-set OASISProviderPrivateKeys|AvatarPassword]
              [--dry-run | --execute --backup <new file>] [--batch-size <1-1000>] [--max-batches <n>]
              [--prompt | --old-key-env <NAME> --new-key-env <NAME>]
          NextGenSoftware.OASIS.KeyRotation --dna <OASIS_DNA.json> --rollback <backup file> [--key-set ...]
              [--dry-run | --execute] [--prompt | --old-key-env <NAME> --new-key-env <NAME>]

        Re-encrypts the values stored under an OASISDNA Security.<key set>.Rijndael256Key with a new key, in the
        MongoDB database named by the DNA's StorageProviders.MongoDBOASIS settings.

        Keys are read only from environment variables (default OASIS_ROTATION_OLD_KEY and OASIS_ROTATION_NEW_KEY) or,
        with --prompt, from hidden console input. They are never accepted as arguments and never printed.

          --dry-run       Default. Counts the values per field and checks each decrypts with the old key (or is
                          already under the new key, when that is supplied). Writes nothing.
          --execute       Re-encrypts. Requires --backup: a new local file that receives each record's old and new
                          ciphertext before the record is written. Keep it offline: the old key decrypts it.
                          Stops at the first value that fails verification; nothing is written after it.
          --rollback      Restores the old ciphertext from a backup wherever the new ciphertext is still stored.
          --batch-size    Records read per batch (default 100).
          --max-batches   Stop after this many batches; run again to continue (already-rotated values are skipped).

        Output is a JSON report of counts only. A complete run also checks it reached every record (recordsInStore)
        and counts secret-looking values outside the rotated fields (unhandledSecretValues); either is a problem. Exit codes: 0 clean, 1 problems found or the run failed,
        2 invalid arguments or configuration, 3 stopped at --max-batches (run again to continue).
        """;

    public string? DnaPath { get; private set; }
    public KeySet KeySet { get; private set; } = KeySet.OASISProviderPrivateKeys;
    public bool Execute { get; private set; }
    public string? BackupPath { get; private set; }
    public string? RollbackPath { get; private set; }
    public int BatchSize { get; private set; } = DefaultBatchSize;
    public int? MaxBatches { get; private set; }
    public bool Prompt { get; private set; }
    public string OldKeyVariable { get; private set; } = DefaultOldKeyVariable;
    public string NewKeyVariable { get; private set; } = DefaultNewKeyVariable;
    public bool Help { get; private set; }

    public bool IsRollback => RollbackPath != null;

    /// <summary>Parses the arguments; returns an error code and message, never echoing an argument value.</summary>
    internal static (RotationOptions? Options, string? ErrorCode, string? Error) Parse(IReadOnlyList<string> args, Func<string, bool> fileExists)
    {
        var options = new RotationOptions();
        bool dryRun = false;

        for (int i = 0; i < args.Count; i++)
        {
            string name = args[i];

            switch (name)
            {
                case "--help":
                case "-h":
                    options.Help = true;
                    return (options, null, null);

                case "--dry-run":
                    dryRun = true;
                    continue;

                case "--execute":
                    options.Execute = true;
                    continue;

                case "--prompt":
                    options.Prompt = true;
                    continue;
            }

            if (IsKeyArgument(name))
                return Fail("KEY_ARGUMENT_REFUSED", "Keys are never accepted as arguments. Use environment variables or --prompt.");

            if (!name.StartsWith("--", StringComparison.Ordinal))
                return Fail("ARGUMENT_INVALID", "Unexpected argument.");

            if (!ValueOptions.Contains(name))
                return Fail("ARGUMENT_INVALID", "Unknown option. See --help.");

            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                return Fail("ARGUMENT_INVALID", $"{name} needs a value.");

            string value = args[++i];

            switch (name)
            {
                case "--dna":
                    options.DnaPath = value;
                    break;

                case "--key-set":
                    if (!Enum.TryParse(value, ignoreCase: false, out KeySet keySet) || !Enum.IsDefined(keySet))
                        return Fail("KEY_SET_INVALID", "--key-set must be OASISProviderPrivateKeys or AvatarPassword.");
                    options.KeySet = keySet;
                    break;

                case "--backup":
                    options.BackupPath = value;
                    break;

                case "--rollback":
                    options.RollbackPath = value;
                    break;

                case "--batch-size":
                    if (!int.TryParse(value, out int batchSize) || batchSize < 1 || batchSize > MaxBatchSize)
                        return Fail("BATCH_SIZE_INVALID", $"--batch-size must be between 1 and {MaxBatchSize}.");
                    options.BatchSize = batchSize;
                    break;

                case "--max-batches":
                    if (!int.TryParse(value, out int maxBatches) || maxBatches < 1)
                        return Fail("MAX_BATCHES_INVALID", "--max-batches must be a positive number.");
                    options.MaxBatches = maxBatches;
                    break;

                case "--old-key-env":
                    if (!IsVariableName(value))
                        return Fail("KEY_VARIABLE_INVALID", "--old-key-env must name an environment variable.");
                    options.OldKeyVariable = value;
                    break;

                case "--new-key-env":
                    if (!IsVariableName(value))
                        return Fail("KEY_VARIABLE_INVALID", "--new-key-env must name an environment variable.");
                    options.NewKeyVariable = value;
                    break;

            }
        }

        if (dryRun && options.Execute)
            return Fail("MODE_INVALID", "Choose --dry-run or --execute, not both.");

        if (string.IsNullOrWhiteSpace(options.DnaPath))
            return Fail("DNA_REQUIRED", "--dna must name the OASIS_DNA.json for the target deployment.");

        if (!fileExists(options.DnaPath))
            return Fail("DNA_NOT_FOUND", "The --dna file does not exist.");

        if (options.IsRollback)
        {
            if (options.BackupPath != null || options.MaxBatches != null)
                return Fail("MODE_INVALID", "--rollback reads its backup file; --backup and --max-batches do not apply.");

            if (!fileExists(options.RollbackPath!))
                return Fail("BACKUP_NOT_FOUND", "The --rollback backup file does not exist.");
        }
        else if (options.Execute)
        {
            if (string.IsNullOrWhiteSpace(options.BackupPath))
                return Fail("BACKUP_REQUIRED", "--execute needs --backup <new file>.");

            if (fileExists(options.BackupPath))
                return Fail("BACKUP_EXISTS", "The --backup file already exists; name a new file for each run.");
        }
        else if (options.BackupPath != null)
        {
            return Fail("MODE_INVALID", "--backup is only used with --execute.");
        }

        if (options.OldKeyVariable == options.NewKeyVariable)
            return Fail("KEY_VARIABLE_INVALID", "The old and new key variables must differ.");

        return (options, null, null);
    }

    /// <summary>Options that take a value. Only these names are ever quoted back in an error.</summary>
    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "--dna", "--key-set", "--backup", "--rollback", "--batch-size", "--max-batches", "--old-key-env", "--new-key-env"
    };

    private static (RotationOptions?, string?, string?) Fail(string code, string message) => (null, code, message);

    private static bool IsKeyArgument(string name)
    {
        string option = name.Split('=')[0].ToLowerInvariant();
        return option is "--key" or "--old-key" or "--new-key" or "--rijndael256key" or "--oldkey" or "--newkey"
            || (name.Contains('=') && option.Contains("key", StringComparison.Ordinal));
    }

    private static bool IsVariableName(string value)
        => value.Length > 0 && (char.IsLetter(value[0]) || value[0] == '_') && value.All(c => char.IsLetterOrDigit(c) || c == '_');
}
