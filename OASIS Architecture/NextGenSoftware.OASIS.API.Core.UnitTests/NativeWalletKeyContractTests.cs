using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class NativeWalletKeyContractTests
{
    [Fact]
    public async Task UnregisteredProviderCannotInventKeysOrCreateAWallet()
    {
        var dna = new OASISDNA();
        var providers = new ProviderManager(null, dna);
        var keys = new KeyManager(null, dna, providers);
        var sync = keys.GenerateKeyPairWithWalletAddress(ProviderType.SolanaOASIS);
        var asyncResult = await keys.GenerateKeyPairWithWalletAddressAsync(ProviderType.SolanaOASIS);
        Assert.True(sync.IsError); Assert.Null(sync.Result);
        Assert.True(asyncResult.IsError); Assert.Null(asyncResult.Result);
        Assert.Equal("WALLET_KEYPAIR_PROVIDER_UNAVAILABLE", sync.ErrorCode);
        Assert.Equal(sync.ErrorCode, asyncResult.ErrorCode);
        var wallets = new WalletManager(null, dna, providers);
        var candidate = wallets.CreateWalletWithoutSaving(Guid.NewGuid(), "Unregistered native wallet", "",
            ProviderType.SolanaOASIS);
        Assert.True(candidate.IsError); Assert.Null(candidate.Result);
        Assert.Equal(sync.ErrorCode, candidate.ErrorCode);
    }

    [Fact]
    public void OptionalPhraseReadDoesNotInventOrDecryptAnAbsentNativePhrase()
    {
        var dna = new OASISDNA();
        var wallets = new WalletManager(null, dna, new ProviderManager(null, dna));
        var original = new ProviderWallet { WalletId = Guid.NewGuid(), SecretRecoveryPhrase = null };
        var result = wallets.ProcessDecryption(original, showSecretWords: true);
        Assert.False(result.IsError); Assert.NotNull(result.Result);
        Assert.Null(result.Result.SecretRecoveryPhrase);
        Assert.Null(original.SecretRecoveryPhrase); Assert.NotSame(original, result.Result);
    }
}
