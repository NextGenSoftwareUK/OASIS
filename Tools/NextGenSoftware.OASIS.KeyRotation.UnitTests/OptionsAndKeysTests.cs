using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

[TestClass]
public class OptionsAndKeysTests
{
    private static readonly Func<string, bool> DnaOnly = path => path == "dna.json";

    private static (RotationOptions? Options, string? Code) Parse(params string[] args)
    {
        var (options, code, _) = RotationOptions.Parse(args, DnaOnly);
        return (options, code);
    }

    [TestMethod]
    public void Defaults_to_a_dry_run_of_the_wallet_key_set()
    {
        var (options, code) = Parse("--dna", "dna.json");

        Assert.IsNull(code);
        Assert.IsFalse(options!.Execute);
        Assert.IsFalse(options.IsRollback);
        Assert.AreEqual(KeySet.OASISProviderPrivateKeys, options.KeySet);
        Assert.AreEqual(RotationOptions.DefaultBatchSize, options.BatchSize);
        Assert.AreEqual(RotationOptions.DefaultOldKeyVariable, options.OldKeyVariable);
        Assert.AreEqual(RotationOptions.DefaultNewKeyVariable, options.NewKeyVariable);
    }

    [DataTestMethod]
    [DataRow("--old-key")]
    [DataRow("--new-key")]
    [DataRow("--key")]
    [DataRow("--Rijndael256Key")]
    public void Keys_are_refused_as_arguments(string option)
        => Assert.AreEqual("KEY_ARGUMENT_REFUSED", Parse("--dna", "dna.json", option, "secret-value").Code);

    [TestMethod]
    public void Keys_are_refused_as_assigned_arguments()
        => Assert.AreEqual("KEY_ARGUMENT_REFUSED", Parse("--dna", "dna.json", "--new-key=secret-value").Code);

    [TestMethod]
    public void Parse_errors_never_echo_argument_values()
    {
        var (_, _, error) = RotationOptions.Parse(new[] { "--dna", "dna.json", "--new-key", "very-secret-value" }, DnaOnly);
        Assert.IsFalse(error!.Contains("very-secret-value", StringComparison.Ordinal));

        (_, _, error) = RotationOptions.Parse(new[] { "--dna", "dna.json", "very-secret-value" }, DnaOnly);
        Assert.IsFalse(error!.Contains("very-secret-value", StringComparison.Ordinal));
    }

    [DataTestMethod]
    [DataRow("BACKUP_REQUIRED", "--execute")]
    [DataRow("BACKUP_EXISTS", "--execute --backup dna.json")]
    [DataRow("MODE_INVALID", "--execute --dry-run --backup b.jsonl")]
    [DataRow("MODE_INVALID", "--backup b.jsonl")]
    [DataRow("MODE_INVALID", "--rollback dna.json --backup b.jsonl")]
    [DataRow("MODE_INVALID", "--rollback dna.json --max-batches 2")]
    [DataRow("BACKUP_NOT_FOUND", "--rollback missing.jsonl")]
    [DataRow("BATCH_SIZE_INVALID", "--batch-size 0")]
    [DataRow("BATCH_SIZE_INVALID", "--batch-size 1001")]
    [DataRow("MAX_BATCHES_INVALID", "--max-batches 0")]
    [DataRow("KEY_SET_INVALID", "--key-set HolonDataEncryption")]
    [DataRow("KEY_VARIABLE_INVALID", "--old-key-env 1BAD")]
    [DataRow("KEY_VARIABLE_INVALID", "--old-key-env SAME --new-key-env SAME")]
    [DataRow("ARGUMENT_INVALID", "--unknown x")]
    [DataRow("ARGUMENT_INVALID", "--batch-size")]
    public void Invalid_combinations_are_refused(string expected, string rest)
        => Assert.AreEqual(expected, Parse(new[] { "--dna", "dna.json" }.Concat(rest.Split(' ')).ToArray()).Code);

    [TestMethod]
    public void Unknown_options_are_not_quoted_back()
    {
        var (_, code, error) = RotationOptions.Parse(new[] { "--dna", "dna.json", "--0f1e2d3c4b5a6978" }, DnaOnly);
        Assert.AreEqual("ARGUMENT_INVALID", code);
        Assert.IsFalse(error!.Contains("0f1e2d3c4b5a6978", StringComparison.Ordinal));
    }

    [TestMethod]
    public void A_missing_DNA_is_refused()
    {
        Assert.AreEqual("DNA_REQUIRED", Parse().Code);
        Assert.AreEqual("DNA_NOT_FOUND", Parse("--dna", "other.json").Code);
    }

    [TestMethod]
    public void Execute_rollback_and_limits_parse()
    {
        var (execute, _) = Parse("--dna", "dna.json", "--execute", "--backup", "new.jsonl", "--batch-size", "25", "--max-batches", "4", "--key-set", "AvatarPassword", "--old-key-env", "OLD_K", "--new-key-env", "NEW_K");
        Assert.IsTrue(execute!.Execute);
        Assert.AreEqual("new.jsonl", execute.BackupPath);
        Assert.AreEqual(25, execute.BatchSize);
        Assert.AreEqual(4, execute.MaxBatches);
        Assert.AreEqual(KeySet.AvatarPassword, execute.KeySet);
        Assert.AreEqual("OLD_K", execute.OldKeyVariable);

        var (rollback, _) = Parse("--dna", "dna.json", "--rollback", "dna.json", "--execute", "--prompt");
        Assert.IsTrue(rollback!.IsRollback);
        Assert.IsTrue(rollback.Execute);
        Assert.IsTrue(rollback.Prompt);
        Assert.IsTrue(Parse("--help").Options!.Help);
    }

    [TestMethod]
    public void Keys_come_from_the_named_environment_variables()
    {
        var options = Parse("--dna", "dna.json", "--execute", "--backup", "b.jsonl").Options!;
        var environment = new Dictionary<string, string> { [options.OldKeyVariable] = Keys.Old, [options.NewKeyVariable] = Keys.New };

        var (keys, code, _) = KeyMaterial.Read(options, name => environment.GetValueOrDefault(name), new FixedPrompt());

        Assert.IsNull(code);
        Assert.AreEqual(Keys.Old, keys!.OldKey);
        Assert.AreEqual(Keys.New, keys.NewKey);
    }

    [TestMethod]
    public void Keys_come_from_hidden_input_with_prompt()
    {
        var options = Parse("--dna", "dna.json", "--prompt").Options!;
        var prompt = new FixedPrompt(Keys.Old, Keys.New);

        var (keys, _, _) = KeyMaterial.Read(options, _ => throw new InvalidOperationException("The environment must not be read with --prompt."), prompt);

        Assert.AreEqual(Keys.New, keys!.NewKey);
        Assert.AreEqual(2, prompt.Labels.Count);
    }

    [TestMethod]
    public void A_dry_run_may_omit_the_new_key_but_a_write_may_not()
    {
        var environment = new Dictionary<string, string> { [RotationOptions.DefaultOldKeyVariable] = Keys.Old };

        var (dryRun, _, _) = KeyMaterial.Read(Parse("--dna", "dna.json").Options!, name => environment.GetValueOrDefault(name), new FixedPrompt());
        Assert.IsNull(dryRun!.NewKey);

        var (execute, code, _) = KeyMaterial.Read(Parse("--dna", "dna.json", "--execute", "--backup", "b.jsonl").Options!, name => environment.GetValueOrDefault(name), new FixedPrompt());
        Assert.IsNull(execute);
        Assert.AreEqual("NEW_KEY_REQUIRED", code);

        var (rollback, rollbackCode, _) = KeyMaterial.Read(Parse("--dna", "dna.json", "--rollback", "dna.json").Options!, name => environment.GetValueOrDefault(name), new FixedPrompt());
        Assert.IsNull(rollback);
        Assert.AreEqual("NEW_KEY_REQUIRED", rollbackCode);
    }

    [DataTestMethod]
    [DataRow(null, "OLD_KEY_REQUIRED")]
    [DataRow("   ", "OLD_KEY_REQUIRED")]
    public void The_old_key_is_required(string? oldKey, string expected)
    {
        var (_, code, _) = KeyMaterial.Read(Parse("--dna", "dna.json", "--prompt").Options!, _ => null, new FixedPrompt(oldKey, Keys.New));
        Assert.AreEqual(expected, code);
    }

    [TestMethod]
    public void Weak_or_identical_new_keys_are_refused_without_quoting_them()
    {
        var options = Parse("--dna", "dna.json", "--prompt").Options!;

        var (_, weak, weakMessage) = KeyMaterial.Read(options, _ => null, new FixedPrompt(Keys.Old, "short-key"));
        Assert.AreEqual("NEW_KEY_WEAK", weak);
        Assert.IsFalse(weakMessage!.Contains("short-key", StringComparison.Ordinal));

        var (_, padded, _) = KeyMaterial.Read(options, _ => null, new FixedPrompt(Keys.Old, " " + Keys.New));
        Assert.AreEqual("NEW_KEY_WEAK", padded);

        var (_, same, sameMessage) = KeyMaterial.Read(options, _ => null, new FixedPrompt(Keys.Old, Keys.Old));
        Assert.AreEqual("KEYS_IDENTICAL", same);
        Assert.IsFalse(sameMessage!.Contains(Keys.Old, StringComparison.Ordinal));
    }

    [TestMethod]
    public void The_DNA_key_is_matched_against_both_keys_without_revealing_it()
    {
        var (keys, _, _) = KeyMaterial.Read(Parse("--dna", "dna.json", "--prompt").Options!, _ => null, new FixedPrompt(Keys.Old, Keys.New));

        Assert.AreEqual("old", keys!.Match(Keys.Old));
        Assert.AreEqual("new", keys.Match(Keys.New));
        Assert.AreEqual("neither", keys.Match(Keys.Other));
        Assert.AreEqual("empty", keys.Match(""));
        Assert.AreEqual("empty", keys.Match(null));
    }
}
