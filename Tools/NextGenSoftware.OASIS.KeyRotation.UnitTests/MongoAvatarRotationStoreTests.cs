using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

/// <summary>
/// The BSON handling of the MongoDB store, on documents shaped like the provider's avatar documents. The context
/// points at an unused loopback port: these tests never open a connection (the integration tests run a real MongoDB).
/// </summary>
[TestClass]
public class MongoAvatarRotationStoreTests
{
    private static MongoDbContext Context() => new("mongodb://127.0.0.1:1", "oasis_key_rotation_unit");

    private static BsonDocument Wallet(string? privateKey, string? phrase) => new()
    {
        { "Id", Guid.NewGuid().ToString() },
        { "PrivateKey", privateKey == null ? BsonNull.Value : new BsonString(privateKey) },
        { "SecretRecoveryPhrase", phrase == null ? BsonNull.Value : new BsonString(phrase) },
        { "PublicKey", "public" }
    };

    private static BsonDocument Avatar(params BsonArray[] walletLists)
    {
        var pairs = new BsonArray();
        for (int i = 0; i < walletLists.Length; i++)
            pairs.Add(new BsonArray { 3 + i, walletLists[i] });

        return new BsonDocument
        {
            { "_id", ObjectId.GenerateNewId() },
            { "Username", "user" },
            { "Password", "r256:abc" },
            { "ProviderWallets", pairs }
        };
    }

    private static BsonDocument Archive(params BsonDocument[] snapshots)
    {
        var records = new BsonArray();
        foreach (BsonDocument snapshot in snapshots)
            records.Add(new BsonDocument { { "bson", snapshot }, { "sha256", MongoAvatarRotationStore.Checksum(snapshot) } });
        return new BsonDocument { { "schema", 2 }, { "records", records } };
    }

    [TestMethod]
    public void Target_names_the_database_and_the_provider_avatar_collection()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);

        Assert.AreEqual("MongoDB", store.Kind);
        Assert.AreEqual("oasis_key_rotation_unit/Avatar", store.Target);
    }

    [TestMethod]
    public void Wallet_secrets_are_found_in_every_provider_list_and_archived_revision()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        BsonDocument previous = Avatar(new BsonArray { Wallet("k-old", "p-old") });
        BsonDocument document = Avatar(new BsonArray { Wallet("k1", "p1"), Wallet("k2", null) }, new BsonArray { Wallet(null, "p3") });
        document["OasisHolonRevisionArchive"] = Archive(previous);

        RotationRecord record = store.ToRecord(document);

        Assert.AreEqual(0, record.ShapeProblems);
        CollectionAssert.AreEquivalent(new[]
        {
            "ProviderWallets.0.1.0.PrivateKey=k1", "ProviderWallets.0.1.0.SecretRecoveryPhrase=p1",
            "ProviderWallets.0.1.1.PrivateKey=k2", "ProviderWallets.0.1.1.SecretRecoveryPhrase=",
            "ProviderWallets.1.1.0.PrivateKey=", "ProviderWallets.1.1.0.SecretRecoveryPhrase=p3",
            "OasisHolonRevisionArchive.records.0.bson.ProviderWallets.0.1.0.PrivateKey=k-old",
            "OasisHolonRevisionArchive.records.0.bson.ProviderWallets.0.1.0.SecretRecoveryPhrase=p-old"
        }, record.Values.Select(value => $"{value.Location.Path}={value.Value}").ToList());
        Assert.IsTrue(record.Values.Where(value => value.Location.Path.StartsWith("Oasis", StringComparison.Ordinal)).All(value => value.Location.ArchiveIndex == 0));
        Assert.IsFalse(record.Values.Any(value => value.Location.Kind == FieldKind.Password), "The wallet key set does not read passwords.");
    }

    [TestMethod]
    public void Secret_looking_values_the_tool_does_not_rotate_are_counted()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        BsonDocument previous = Avatar(new BsonArray { Wallet("k-old", null) });
        previous["ProviderPrivateKey"] = new BsonArray { new BsonArray { 3, "legacy-old" } };
        BsonDocument wallet = Wallet("k1", "p1");
        wallet["PrivateKeyWif"] = "wif";
        wallet["EncryptedMnemonic"] = "";
        BsonDocument document = Avatar(new BsonArray { wallet });
        document["ProviderPrivateKey"] = new BsonArray { new BsonArray { 3, "legacy" }, new BsonArray { 4, BsonNull.Value } };
        document["MetaData"] = new BsonDocument { { "seedPhrase", "words" }, { "PublicKey", "not a secret" } };
        document["OasisHolonRevisionArchive"] = Archive(previous);

        RotationRecord record = store.ToRecord(document);

        // The legacy map (current and archived), the unknown wallet field and the metadata seed phrase; not the
        // rotated PrivateKey/SecretRecoveryPhrase values, empty strings, nulls or non-secret names.
        Assert.AreEqual(4, record.UnhandledSecretValues);
        Assert.AreEqual(0, record.ShapeProblems);
        Assert.AreEqual(3, record.Values.Count(value => value.Value != null));

        var passwords = new MongoAvatarRotationStore(Context(), KeySet.AvatarPassword);
        Assert.AreEqual(0, passwords.ToRecord(document).UnhandledSecretValues, "Only the wallet key set looks for wallet secrets.");
    }

    [TestMethod]
    public void Passwords_are_found_in_the_record_and_archived_revisions_only_for_the_password_key_set()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.AvatarPassword);
        BsonDocument document = Avatar(new BsonArray { Wallet("k1", "p1") });
        document["OasisHolonRevisionArchive"] = Archive(new BsonDocument { { "_id", 1 }, { "Password", "r256:older" } });

        RotationRecord record = store.ToRecord(document);

        CollectionAssert.AreEquivalent(new[] { "Password=r256:abc", "OasisHolonRevisionArchive.records.0.bson.Password=r256:older" },
            record.Values.Select(value => $"{value.Location.Path}={value.Value}").ToList());
    }

    [TestMethod]
    public void The_document_dictionary_representation_is_read_too()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        var document = new BsonDocument
        {
            { "_id", "avatar-1" },
            { "ProviderWallets", new BsonDocument { { "SolanaOASIS", new BsonArray { Wallet("k1", null) } }, { "EthereumOASIS", BsonNull.Value } } }
        };

        RotationRecord record = store.ToRecord(document);

        Assert.AreEqual(0, record.ShapeProblems);
        Assert.AreEqual("k1", record.ValueAt(new FieldLocation(FieldKind.PrivateKey, "ProviderWallets.SolanaOASIS.0.PrivateKey", null)));
    }

    [TestMethod]
    public void Unrecognised_shapes_are_counted_as_problems_not_guessed()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        BsonDocument document = Avatar(new BsonArray { Wallet("k1", null), "not a wallet" });
        document["ProviderWallets"].AsBsonArray.Add(new BsonArray { 1 });
        document["ProviderWallets"].AsBsonArray[0].AsBsonArray[1].AsBsonArray[0].AsBsonDocument["SecretRecoveryPhrase"] = 42;
        BsonDocument revision = Avatar(new BsonArray { Wallet("k-old", null) });
        document["OasisHolonRevisionArchive"] = Archive(revision);
        document["OasisHolonRevisionArchive"]["records"][0]["sha256"] = "0000";

        RotationRecord record = store.ToRecord(document);

        // A non-wallet entry, a malformed pair, a non-string secret, and an archived revision whose checksum fails.
        Assert.AreEqual(4, record.ShapeProblems);
        Assert.IsFalse(record.Values.Any(value => value.Location.InArchive), "A revision that fails its checksum is not read.");

        var dotted = new BsonDocument { { "_id", 1 }, { "ProviderWallets", new BsonDocument { { "a.b", new BsonArray() } } } };
        Assert.AreEqual(1, store.ToRecord(dotted).ShapeProblems);
        Assert.AreEqual(1, store.ToRecord(new BsonDocument { { "_id", 1 }, { "ProviderWallets", 5 } }).ShapeProblems);
        Assert.AreEqual(1, store.ToRecord(new BsonDocument { { "_id", 1 }, { "OasisHolonRevisionArchive", "x" } }).ShapeProblems);
    }

    [TestMethod]
    public void Plan_recomputes_the_checksum_of_each_changed_revision_by_the_provider_rule()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        BsonDocument revision = Avatar(new BsonArray { Wallet("k-old", "p-old"), Wallet("k-other", null) });
        BsonDocument untouched = Avatar(new BsonArray { Wallet("k-untouched", null) });
        BsonDocument document = Avatar(new BsonArray { Wallet("k1", null) });
        document["OasisHolonRevisionArchive"] = Archive(revision, untouched);
        RotationRecord record = store.ToRecord(document);
        var archived = record.Values.Single(value => value.Value == "k-old").Location;
        var current = record.Values.Single(value => value.Value == "k1").Location;

        StoreWrite write = store.Plan(record, new[] { new FieldChange(archived, "k-old", "k-new"), new FieldChange(current, "k1", "k1-new") });

        ChecksumChange checksum = write.Checksums.Single();
        Assert.AreEqual(0, checksum.ArchiveIndex);
        Assert.AreEqual(MongoAvatarRotationStore.Checksum(revision), checksum.Expected);

        // The provider rule (MongoNativeHolonHistory): uppercase hex SHA-256 of the revision's BSON, field order kept.
        BsonDocument expected = revision.DeepClone().AsBsonDocument;
        expected["ProviderWallets"][0][1][0]["PrivateKey"] = "k-new";
        Assert.AreEqual(Convert.ToHexString(SHA256.HashData(expected.ToBson())), checksum.Replacement);
        Assert.AreEqual("k-old", revision["ProviderWallets"][0][1][0]["PrivateKey"].AsString, "Planning does not change the read document.");
        Assert.AreEqual(MongoAvatarRotationStore.ArchiveChecksumPath(0), "OasisHolonRevisionArchive.records.0.sha256");
    }

    [TestMethod]
    public void Plan_refuses_changes_that_do_not_match_the_record()
    {
        var store = new MongoAvatarRotationStore(Context(), KeySet.OASISProviderPrivateKeys);
        RotationRecord record = store.ToRecord(Avatar(new BsonArray { Wallet("k1", null) }));
        var location = record.Values.First().Location;

        Assert.ThrowsException<InvalidOperationException>(() => store.Plan(record, new[] { new FieldChange(location, "other", "new") }));
    }

    [TestMethod]
    public void Ids_round_trip_for_every_id_type()
    {
        foreach (BsonValue id in new BsonValue[] { ObjectId.GenerateNewId(), new BsonString("a\"b"), new BsonBinaryData(Guid.NewGuid(), GuidRepresentation.Standard), new BsonInt64(7) })
        {
            string text = MongoAvatarRotationStore.FormatId(id);
            Assert.AreEqual(id, MongoAvatarRotationStore.ParseId(text), text);
        }
    }
}
