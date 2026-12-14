using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;
using Rijndael256;
using Rijndael = Rijndael256.Rijndael;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

internal static class Keys
{
    internal static readonly string Old = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    internal static readonly string New = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    internal static readonly string Other = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    internal static readonly string Quantum = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>A DNA block as configured in a deployment: the quantum layer on or off.</summary>
    internal static EncryptionSettings Section(bool quantum, bool rijndaelEnabled = true, string? rijndaelKey = null) => new()
    {
        BCryptEncryptionEnabled = true,
        Rijndael256EncryptionEnabled = rijndaelEnabled,
        Rijndael256Key = rijndaelKey ?? Old,
        QuantumEncryptionEnabled = quantum,
        QuantumEncryptionKey = quantum ? Quantum : null
    };

    internal static EncryptionSettings OldSettings(bool quantum) => KeySets.WithKey(Section(quantum), Old);

    internal static EncryptionSettings NewSettings(bool quantum) => KeySets.WithKey(Section(quantum), New);
}

/// <summary>Exactly the Core statements that write and read wallet secrets (WalletManager / KeyManager).</summary>
internal static class CoreWalletCrypto
{
    internal static string Encrypt(string secret, EncryptionSettings settings)
        => PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(secret, settings.Rijndael256Key, KeySize.Aes256), settings);

    internal static string Decrypt(string stored, EncryptionSettings settings)
        => Rijndael.Decrypt(PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings), settings.Rijndael256Key, KeySize.Aes256);
}

/// <summary>
/// An in-memory store with the same guarded-write contract as the MongoDB store, for testing the engine. Hooks let
/// a test change a record between read and write, or tamper with what is read back.
/// </summary>
internal sealed class MemoryStore : IRotationStore
{
    private readonly SortedDictionary<string, Dictionary<FieldLocation, string?>> _records = new(StringComparer.Ordinal);

    public string Kind => "Memory";
    public string Target => "memory/records";
    public int Applies { get; private set; }
    public Dictionary<string, int> ShapeProblems { get; } = new();
    public Action<string>? BeforeApply { get; set; }
    public Func<string, FieldLocation, string?, string?>? ReadBackOverride { get; set; }

    public void Put(string id, FieldLocation location, string? value)
    {
        if (!_records.TryGetValue(id, out var record))
            _records[id] = record = new Dictionary<FieldLocation, string?>();
        record[location] = value;
    }

    public string? Get(string id, FieldLocation location) => _records[id][location];

    public IReadOnlyDictionary<string, Dictionary<FieldLocation, string?>> Snapshot()
        => _records.ToDictionary(pair => pair.Key, pair => new Dictionary<FieldLocation, string?>(pair.Value));

    public async IAsyncEnumerable<IReadOnlyList<RotationRecord>> ReadBatchesAsync(int batchSize, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var chunk in _records.Keys.ToList().Chunk(batchSize))
        {
            await Task.Yield();
            yield return chunk.Select(id => ToRecord(id, null)).ToList();
        }
    }

    public Task<RotationRecord?> ReadAsync(string id, CancellationToken cancellationToken)
        => Task.FromResult(_records.ContainsKey(id) ? ToRecord(id, ReadBackOverride) : null);

    /// <summary>Records the store reports holding: the real count, or an override to simulate records never reached.</summary>
    public long? CountOverride { get; set; }

    public Dictionary<string, int> UnhandledSecretValues { get; } = new();

    public Task<long> CountAsync(CancellationToken cancellationToken) => Task.FromResult(CountOverride ?? _records.Count);

    public StoreWrite Plan(RotationRecord record, IReadOnlyList<FieldChange> changes)
        => new(record.Id, changes, Array.Empty<ChecksumChange>());

    public Task<ApplyOutcome> ApplyAsync(StoreWrite write, CancellationToken cancellationToken)
    {
        BeforeApply?.Invoke(write.RecordId);

        if (!_records.TryGetValue(write.RecordId, out var record) || write.Changes.Any(change => record.GetValueOrDefault(change.Location) != change.Expected))
            return Task.FromResult(ApplyOutcome.Conflict);

        foreach (FieldChange change in write.Changes)
            record[change.Location] = change.Replacement;

        Applies++;
        return Task.FromResult(ApplyOutcome.Applied);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private RotationRecord ToRecord(string id, Func<string, FieldLocation, string?, string?>? overrideValue)
        => new(id, _records[id].Select(pair => new StoredValue(pair.Key, overrideValue == null ? pair.Value : overrideValue(id, pair.Key, pair.Value))).ToList(),
            ShapeProblems.GetValueOrDefault(id), id, UnhandledSecretValues.GetValueOrDefault(id));
}

internal sealed class FixedPrompt : ISecretPrompt
{
    private readonly Queue<string?> _answers;

    public FixedPrompt(params string?[] answers) => _answers = new Queue<string?>(answers);

    public List<string> Labels { get; } = new();

    public string? Read(string label)
    {
        Labels.Add(label);
        return _answers.Dequeue();
    }
}

internal static class TestDna
{
    /// <summary>A copy of the committed DNA template with the MongoDB settings and key blocks set for a test.</summary>
    internal static string Write(string directory, bool quantum, string? providerKey = null, bool withMongo = true)
    {
        string template = Path.Combine(AppContext.BaseDirectory, "TemplateDNA", "OASIS_DNA.json");
        JsonNode dna = JsonNode.Parse(File.ReadAllText(template).TrimStart('﻿'))!;
        JsonNode mongo = dna["OASIS"]!["StorageProviders"]!["MongoDBOASIS"]!;
        mongo["ConnectionString"] = withMongo ? "mongodb://127.0.0.1:1" : "";
        mongo["DBName"] = "oasis_key_rotation_unit";

        foreach (string block in new[] { "OASISProviderPrivateKeys", "AvatarPassword" })
        {
            JsonNode section = dna["OASIS"]!["Security"]![block]!;
            section["Rijndael256EncryptionEnabled"] = true;
            section["Rijndael256Key"] = providerKey ?? Keys.Old;
            section["QuantumEncryptionEnabled"] = quantum;
            section["QuantumEncryptionKey"] = quantum ? Keys.Quantum : "";
        }

        string path = Path.Combine(directory, "OASIS_DNA.json");
        File.WriteAllText(path, dna.ToJsonString());
        return path;
    }
}
