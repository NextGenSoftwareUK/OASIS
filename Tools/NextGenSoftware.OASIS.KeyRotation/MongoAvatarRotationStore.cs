using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>
/// The encrypted fields of the MongoDB provider's "Avatar" collection, reached through the provider's own
/// <see cref="MongoDbContext"/> built from the DNA's StorageProviders.MongoDBOASIS ConnectionString and DBName.
/// <para>
/// Where the values are. MongoDBOASIS stores <c>IAvatar.ProviderWallets</c> on the avatar document (WalletManager
/// SaveProviderWalletsToAvatar), as ArrayOfArrays: <c>ProviderWallets.[i].1.[j].PrivateKey</c> and
/// <c>.SecretRecoveryPhrase</c>. <c>Password</c> is a top-level field. When version control is on, earlier
/// revisions of the whole document are kept in <c>OasisHolonRevisionArchive.records.[k].bson</c>, each with a
/// SHA-256 <c>sha256</c> checksum of its BSON, so they hold copies of the old ciphertext too.
/// </para>
/// <para>
/// Why direct, guarded updates and not the provider's avatar API. The provider has no operation that changes one
/// field: SaveAvatar rewrites the whole document through the avatar mapping, advances its version, and with
/// version control on archives the current revision, which would copy the old-key ciphertext into the history the
/// rotation is meant to clear. It has no operation that rewrites archived revisions, and no compare-and-set.
/// Activating the provider is also avoided: activation ensures indexes and upgrades CQL membership, and a dry run
/// must write nothing. So this store reads the documents as raw BSON and writes each change with a single
/// <c>UpdateOne</c> whose filter requires the exact old ciphertext (and old archive checksum) at the exact path,
/// setting only those paths and the recomputed checksums. Every other field and every byte of the rest of each
/// archived revision is left as it was. Recomputed checksums use the provider's own rule (MongoNativeHolonHistory:
/// uppercase hex SHA-256 of the revision's BSON).
/// </para>
/// <para>
/// For the wallet key set the whole document is read, so a secret-looking field anywhere else (a legacy
/// <c>ProviderPrivateKey</c> map, an unknown wallet field) is counted as an unhandled secret value instead of
/// being missed.
/// </para>
/// </summary>
internal sealed class MongoAvatarRotationStore : IRotationStore
{
    internal const string ArchiveField = "OasisHolonRevisionArchive";
    internal const string WalletsField = "ProviderWallets";
    internal const string PasswordField = "Password";

    private static readonly JsonWriterSettings IdJson = new() { OutputMode = JsonOutputMode.CanonicalExtendedJson };

    private readonly IMongoCollection<BsonDocument> _avatars;
    private readonly IReadOnlyList<FieldKind> _fields;

    /// <summary>The fields read for the password key set; null (the whole document) for the wallet key set.</summary>
    private readonly ProjectionDefinition<BsonDocument>? _projection;

    /// <summary>Field-name parts (lowercase) that mark a value as a wallet secret wherever it is stored.</summary>
    private static readonly string[] SecretNameParts = { "privatekey", "secretrecoveryphrase", "secretwords", "mnemonic", "seedphrase" };

    public MongoAvatarRotationStore(MongoDbContext context, KeySet keySet)
    {
        ArgumentNullException.ThrowIfNull(context);
        string collection = context.Avatar.CollectionNamespace.CollectionName;
        _avatars = context.MongoDB.GetCollection<BsonDocument>(collection).WithWriteConcern(WriteConcern.WMajority.With(journal: true));
        _fields = KeySets.Fields(keySet);
        Target = $"{context.MongoDB.DatabaseNamespace.DatabaseName}/{collection}";

        _projection = _fields.Any(IsWalletField)
            ? null
            : Builders<BsonDocument>.Projection.Include("_id").Include(ArchiveField).Include(PasswordField);
    }

    public string Kind => "MongoDB";

    public string Target { get; }

    public async IAsyncEnumerable<IReadOnlyList<RotationRecord>> ReadBatchesAsync(int batchSize, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        BsonValue? last = null;

        while (true)
        {
            FilterDefinition<BsonDocument> filter = last == null
                ? Builders<BsonDocument>.Filter.Empty
                : Builders<BsonDocument>.Filter.Gt("_id", last);

            List<BsonDocument> documents = await Projected(_avatars.Find(filter)
                .Sort(Builders<BsonDocument>.Sort.Ascending("_id"))
                .Limit(batchSize))
                .ToListAsync(cancellationToken);

            if (documents.Count == 0)
                yield break;

            last = documents[^1]["_id"];
            yield return documents.Select(ToRecord).ToList();
        }
    }

    public async Task<RotationRecord?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        BsonDocument? document = await Projected(_avatars.Find(new BsonDocument("_id", ParseId(id))))
            .FirstOrDefaultAsync(cancellationToken);

        return document == null ? null : ToRecord(document);
    }

    public Task<long> CountAsync(CancellationToken cancellationToken)
        => _avatars.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: cancellationToken);

    private IFindFluent<BsonDocument, BsonDocument> Projected(IFindFluent<BsonDocument, BsonDocument> find)
        => _projection == null ? find : find.Project(_projection);

    public StoreWrite Plan(RotationRecord record, IReadOnlyList<FieldChange> changes)
    {
        var document = (BsonDocument)record.StoreState;
        var checksums = new List<ChecksumChange>();

        foreach (FieldChange change in changes)
        {
            if (record.ValueAt(change.Location) != change.Expected)
                throw new InvalidOperationException("A planned change does not match the record it was planned for.");
        }

        foreach (IGrouping<int, FieldChange> revision in changes.Where(change => change.Location.InArchive).GroupBy(change => change.Location.ArchiveIndex!.Value))
        {
            BsonDocument entry = document[ArchiveField]["records"][revision.Key].AsBsonDocument;
            BsonDocument snapshot = entry["bson"].AsBsonDocument.DeepClone().AsBsonDocument;
            string prefix = ArchiveSnapshotPrefix(revision.Key);

            foreach (FieldChange change in revision)
                SetString(snapshot, change.Location.Path[prefix.Length..], change.Replacement);

            checksums.Add(new ChecksumChange(revision.Key, entry["sha256"].AsString, Checksum(snapshot)));
        }

        return new StoreWrite(record.Id, changes, checksums);
    }

    public async Task<ApplyOutcome> ApplyAsync(StoreWrite write, CancellationToken cancellationToken)
    {
        var filter = new BsonDocument("_id", ParseId(write.RecordId));
        var set = new BsonDocument();

        foreach (FieldChange change in write.Changes)
        {
            filter.Add(change.Location.Path, change.Expected);
            set.Add(change.Location.Path, change.Replacement);
        }

        foreach (ChecksumChange checksum in write.Checksums)
        {
            string path = ArchiveChecksumPath(checksum.ArchiveIndex);
            filter.Add(path, checksum.Expected);
            set.Add(path, checksum.Replacement);
        }

        UpdateResult result = await _avatars.UpdateOneAsync(filter, new BsonDocument("$set", set), cancellationToken: cancellationToken);

        if (!result.IsAcknowledged)
            throw new InvalidOperationException("MongoDB did not acknowledge the guarded update.");

        return result.MatchedCount == 1 ? ApplyOutcome.Applied : ApplyOutcome.Conflict;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    internal static string Checksum(BsonDocument revision) => Convert.ToHexString(SHA256.HashData(revision.ToBson()));

    internal static string ArchiveSnapshotPrefix(int index) => $"{ArchiveField}.records.{index}.bson.";

    internal static string ArchiveChecksumPath(int index) => $"{ArchiveField}.records.{index}.sha256";

    internal static string FormatId(BsonValue id) => id.ToJson(IdJson);

    internal static BsonValue ParseId(string id) => BsonSerializer.Deserialize<BsonDocument>("{\"_id\":" + id + "}")["_id"];

    private static bool IsWalletField(FieldKind kind) => kind is FieldKind.PrivateKey or FieldKind.SecretRecoveryPhrase;

    internal RotationRecord ToRecord(BsonDocument document)
    {
        var values = new List<StoredValue>();
        int problems = 0;

        Collect(document, null, string.Empty, values, ref problems);

        if (document.TryGetValue(ArchiveField, out BsonValue archive))
        {
            if (!archive.IsBsonDocument || !archive.AsBsonDocument.TryGetValue("records", out BsonValue records) || !records.IsBsonArray)
            {
                problems++;
            }
            else
            {
                for (int index = 0; index < records.AsBsonArray.Count; index++)
                {
                    BsonValue entry = records.AsBsonArray[index];

                    // Only the BSON snapshot format is defined for accounts; its checksum must verify before and after.
                    if (!entry.IsBsonDocument
                        || !entry.AsBsonDocument.TryGetValue("bson", out BsonValue snapshot) || !snapshot.IsBsonDocument
                        || !entry.AsBsonDocument.TryGetValue("sha256", out BsonValue checksum) || !checksum.IsString
                        || Checksum(snapshot.AsBsonDocument) != checksum.AsString)
                    {
                        problems++;
                        continue;
                    }

                    Collect(snapshot.AsBsonDocument, index, ArchiveSnapshotPrefix(index), values, ref problems);
                }
            }
        }

        int unhandled = 0;

        if (_fields.Any(IsWalletField))
        {
            var handled = new HashSet<string>(values.Select(value => value.Location.Path), StringComparer.Ordinal);
            unhandled = CountUnhandledSecrets(document, string.Empty, handled, inSecretField: false, root: true);

            if (document.TryGetValue(ArchiveField, out BsonValue archived) && archived.IsBsonDocument
                && archived.AsBsonDocument.TryGetValue("records", out BsonValue entries) && entries.IsBsonArray)
            {
                for (int index = 0; index < entries.AsBsonArray.Count; index++)
                {
                    // Every revision is searched, including one whose checksum failed (already a shape problem).
                    if (entries.AsBsonArray[index].IsBsonDocument
                        && entries.AsBsonArray[index].AsBsonDocument.TryGetValue("bson", out BsonValue snapshot) && snapshot.IsBsonDocument)
                    {
                        unhandled += CountUnhandledSecrets(snapshot, ArchiveSnapshotPrefix(index)[..^1], handled, inSecretField: false, root: false);
                    }
                }
            }
        }

        return new RotationRecord(FormatId(document["_id"]), values, problems, document, unhandled);
    }

    /// <summary>
    /// Non-empty strings at or below a field whose name looks like a wallet secret, at paths not in <paramref name="handled"/>.
    /// The revision archive is skipped at the document root; its snapshots are searched separately.
    /// </summary>
    private static int CountUnhandledSecrets(BsonValue value, string path, HashSet<string> handled, bool inSecretField, bool root)
    {
        if (value.IsString)
            return inSecretField && value.AsString.Length > 0 && !handled.Contains(path) ? 1 : 0;

        int count = 0;

        if (value.IsBsonDocument)
        {
            foreach (BsonElement element in value.AsBsonDocument)
            {
                if (root && element.Name == ArchiveField)
                    continue;

                string name = element.Name.ToLowerInvariant();
                count += CountUnhandledSecrets(element.Value, path.Length == 0 ? element.Name : path + "." + element.Name, handled,
                    inSecretField || SecretNameParts.Any(part => name.Contains(part, StringComparison.Ordinal)), root: false);
            }
        }
        else if (value.IsBsonArray)
        {
            for (int i = 0; i < value.AsBsonArray.Count; i++)
                count += CountUnhandledSecrets(value.AsBsonArray[i], path + "." + i, handled, inSecretField, root: false);
        }

        return count;
    }

    private void Collect(BsonDocument document, int? archiveIndex, string prefix, List<StoredValue> values, ref int problems)
    {
        if (_fields.Contains(FieldKind.Password) && document.TryGetValue(PasswordField, out BsonValue password))
            AddString(values, ref problems, password, new FieldLocation(FieldKind.Password, prefix + PasswordField, archiveIndex));

        if (!_fields.Any(IsWalletField) || !document.TryGetValue(WalletsField, out BsonValue wallets) || wallets.IsBsonNull)
            return;

        if (wallets.IsBsonArray)
        {
            // Dictionary<ProviderType, List<ProviderWallet>> as ArrayOfArrays: [[providerType, [wallet, ...]], ...].
            BsonArray pairs = wallets.AsBsonArray;

            for (int i = 0; i < pairs.Count; i++)
            {
                if (!pairs[i].IsBsonArray || pairs[i].AsBsonArray.Count != 2)
                {
                    problems++;
                    continue;
                }

                CollectWallets(pairs[i].AsBsonArray[1], $"{prefix}{WalletsField}.{i}.1", archiveIndex, values, ref problems);
            }
        }
        else if (wallets.IsBsonDocument)
        {
            // The Document dictionary representation: { providerType: [wallet, ...], ... }.
            foreach (BsonElement element in wallets.AsBsonDocument)
            {
                if (element.Name.Contains('.') || element.Name.StartsWith('$'))
                {
                    problems++;
                    continue;
                }

                CollectWallets(element.Value, $"{prefix}{WalletsField}.{element.Name}", archiveIndex, values, ref problems);
            }
        }
        else
        {
            problems++;
        }
    }

    private void CollectWallets(BsonValue list, string path, int? archiveIndex, List<StoredValue> values, ref int problems)
    {
        if (list.IsBsonNull)
            return;

        if (!list.IsBsonArray)
        {
            problems++;
            return;
        }

        for (int j = 0; j < list.AsBsonArray.Count; j++)
        {
            if (!list.AsBsonArray[j].IsBsonDocument)
            {
                problems++;
                continue;
            }

            BsonDocument wallet = list.AsBsonArray[j].AsBsonDocument;

            foreach (FieldKind kind in _fields.Where(IsWalletField))
            {
                if (wallet.TryGetValue(kind.ToString(), out BsonValue secret))
                    AddString(values, ref problems, secret, new FieldLocation(kind, $"{path}.{j}.{kind}", archiveIndex));
            }
        }
    }

    private static void AddString(List<StoredValue> values, ref int problems, BsonValue value, FieldLocation location)
    {
        if (value.IsString)
            values.Add(new StoredValue(location, value.AsString));
        else if (value.IsBsonNull)
            values.Add(new StoredValue(location, null));
        else
            problems++;
    }

    /// <summary>Replaces the string at a dotted path (array indexes as numbers), keeping every element's position.</summary>
    private static void SetString(BsonDocument root, string path, string value)
    {
        string[] segments = path.Split('.');
        BsonValue container = root;

        for (int i = 0; i < segments.Length - 1; i++)
            container = container.IsBsonArray ? container.AsBsonArray[int.Parse(segments[i])] : container.AsBsonDocument[segments[i]];

        string last = segments[^1];

        if (container.IsBsonArray)
            container.AsBsonArray[int.Parse(last)] = new BsonString(value);
        else
            container.AsBsonDocument[last] = new BsonString(value);
    }
}
