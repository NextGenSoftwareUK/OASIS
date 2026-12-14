using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

/// <summary>
/// Values the tool rotated are read by the Core code that reads them at runtime, configured by a DNA holding the new
/// key: WalletManager (its decryption of a wallet's private key and recovery phrase) and the password check
/// AvatarManager runs at login (PasswordEncryptionHelper.VerifyPassword with Security.AvatarPassword).
/// </summary>
[TestClass]
public class CoreReadPathTests
{
    private const string Phrase = "synthetic test phrase one two three four five six seven eight nine";
    private static readonly FieldLocation PrivateKey0 = new(FieldKind.PrivateKey, "ProviderWallets.0.1.0.PrivateKey", null);
    private static readonly FieldLocation Phrase0 = new(FieldKind.SecretRecoveryPhrase, "ProviderWallets.0.1.0.SecretRecoveryPhrase", null);
    private static readonly FieldLocation Password = new(FieldKind.Password, "Password", null);

    private static OASISDNA Dna(EncryptionSettings walletKeys, EncryptionSettings passwords) => new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            Security = new SecuritySettings { OASISProviderPrivateKeys = walletKeys, AvatarPassword = passwords }
        }
    };

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task WalletManager_with_the_new_key_reads_the_rotated_wallet_secrets(bool quantum)
    {
        string walletKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var store = new MemoryStore();
        store.Put("a", PrivateKey0, CoreWalletCrypto.Encrypt(walletKey, Keys.OldSettings(quantum)));
        store.Put("a", Phrase0, CoreWalletCrypto.Encrypt(Phrase, Keys.OldSettings(quantum)));
        string directory = Directory.CreateTempSubdirectory("keyrot-core-").FullName;

        try
        {
            using (BackupWriter backup = BackupWriter.Create(Path.Combine(directory, "b.jsonl"), new BackupHeader(BackupHeader.FormatName,
                       BackupHeader.CurrentVersion, KeySet.OASISProviderPrivateKeys, store.Kind, store.Target, DateTimeOffset.UtcNow)))
            {
                RotationReport report = await new RotationEngine(KeySet.OASISProviderPrivateKeys, Keys.OldSettings(quantum), Keys.NewSettings(quantum))
                    .RotateAsync(store, 100, null, backup, CancellationToken.None);
                Assert.AreEqual("clean", report.Result, report.ToJson());
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "core-read-path" };
        avatar.ProviderWallets[ProviderType.SolanaOASIS] = new List<IProviderWallet>
        {
            new ProviderWallet
            {
                Id = Guid.NewGuid(), ProviderType = ProviderType.SolanaOASIS, PublicKey = "public-1",
                PrivateKey = store.Get("a", PrivateKey0), SecretRecoveryPhrase = store.Get("a", Phrase0)
            }
        };

        OASISDNA rotatedDna = Dna(Keys.Section(quantum, rijndaelKey: Keys.New), Keys.Section(quantum));

        // The public constructor binds the process ProviderManager, whose DNA the boot loader sets at runtime.
        OASISDNA? previous = ProviderManager.Instance.OASISDNA;
        ProviderManager.Instance.OASISDNA = rotatedDna;

        try
        {
            var withNewKey = new WalletManager(null, rotatedDna);
            var read = withNewKey.GetWalletThatPublicKeyBelongsTo("public-1", avatar, showPrivateKey: true, showSecretWords: true);

            Assert.IsFalse(read.IsError, read.Message);
            Assert.AreEqual(walletKey, read.Result.PrivateKey);
            Assert.AreEqual(Phrase, read.Result.SecretRecoveryPhrase);
            Assert.AreNotEqual(walletKey, avatar.ProviderWallets[ProviderType.SolanaOASIS][0].PrivateKey, "The stored wallet stays encrypted.");

            var withOldKey = new WalletManager(null, Dna(Keys.Section(quantum), Keys.Section(quantum)));
            var stale = withOldKey.GetWalletThatPublicKeyBelongsTo("public-1", avatar, showPrivateKey: true, showSecretWords: true);
            Assert.IsTrue(stale.IsError || stale.Result?.PrivateKey != walletKey, "A DNA still holding the old key must not read the rotated value.");
        }
        finally
        {
            ProviderManager.Instance.OASISDNA = previous;
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task The_login_password_check_with_the_new_key_accepts_the_rotated_hash(bool quantum)
    {
        var store = new MemoryStore();
        store.Put("a", Password, PasswordEncryptionHelper.HashPassword("correct horse battery staple", Keys.OldSettings(quantum)));
        string directory = Directory.CreateTempSubdirectory("keyrot-core-").FullName;

        try
        {
            using BackupWriter backup = BackupWriter.Create(Path.Combine(directory, "p.jsonl"), new BackupHeader(BackupHeader.FormatName,
                BackupHeader.CurrentVersion, KeySet.AvatarPassword, store.Kind, store.Target, DateTimeOffset.UtcNow));
            RotationReport report = await new RotationEngine(KeySet.AvatarPassword, Keys.OldSettings(quantum), Keys.NewSettings(quantum))
                .RotateAsync(store, 100, null, backup, CancellationToken.None);
            Assert.AreEqual("clean", report.Result, report.ToJson());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        // AvatarManager passes OASISDNA.OASIS.Security.AvatarPassword exactly as the DNA holds it.
        EncryptionSettings deployedNew = Dna(Keys.Section(quantum), Keys.Section(quantum, rijndaelKey: Keys.New)).OASIS.Security.AvatarPassword;
        EncryptionSettings deployedOld = Dna(Keys.Section(quantum), Keys.Section(quantum)).OASIS.Security.AvatarPassword;
        Assert.IsTrue(PasswordEncryptionHelper.VerifyPassword("correct horse battery staple", store.Get("a", Password)!, deployedNew));
        Assert.IsFalse(PasswordEncryptionHelper.VerifyPassword("correct horse battery staple", store.Get("a", Password)!, deployedOld));
    }
}
