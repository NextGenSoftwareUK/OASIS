using NBitcoin;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers.Crypto;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Addresses and wallet signatures per chain, against values made with the chains' own libraries (ethers, TronWeb, bitcoinjs-lib,
/// bitcoinjs-message, @solana/web3.js, tweetnacl). The key is the public example key of the web3.js documentation; it holds nothing.
/// </summary>
public sealed class ChainAddressAndSignatureTests
{
    private const string ExampleKey = "4c0883a69102937d6231471b5dbb6204fe5129617082792ae468d01a3f362318";
    private const string PublicKey = "044e3b81af9c2234cad09d679ce6035ed1392347ce64ce405f5dcd36228a25de6e47fd35c4215d1edf53e6f83de344615ce719bdb0fd878f6ed76f06dd277956de";
    private const string CompressedPublicKey = "024e3b81af9c2234cad09d679ce6035ed1392347ce64ce405f5dcd36228a25de6e";
    private const string EvmAddress = "0x2c7536E3605D9C16a7a3D7b1898e529396a65c23";
    private const string TronAddress = "TE2H9hWjzYdwzDFRJfx9BFhr4MmjH1CHaz";
    private const string SolanaAddress = "9fijMemJYwXS5QD85Qxsq7iKqvSebgb6LvpGftgkeigk";
    private const string SolanaSecretKey = "2XAnC1UuoiLJxbjCq2YxSWfyGSLTGtSCqNpGpMgspYeFh35r4CCqCLNGZA7N1LoyxoXnXXyCwcqkQud8pa5QriQC";
    private const string SolanaSeed = "67oWskEu7KUTtpeasQAv5rEtrKhe3BK2Vsm7tDbmosdy";
    private static readonly Guid Avatar = new("7d3c1f0a-5b1e-4c55-9a63-0f3c2b8e4d10");
    private static readonly Network Bitcoin = Network.Main;

    [Theory]
    [InlineData(ProviderType.EthereumOASIS, ExampleKey, EvmAddress)]
    [InlineData(ProviderType.PolygonOASIS, "0x" + ExampleKey, EvmAddress)]
    [InlineData(ProviderType.TRONOASIS, ExampleKey, TronAddress)]
    [InlineData(ProviderType.BitcoinOASIS, ExampleKey, "1FB3WSwtExGLQUmNp4AQF66tAwAQp6igW3")]
    [InlineData(ProviderType.SolanaOASIS, SolanaSecretKey, SolanaAddress)]
    [InlineData(ProviderType.SolanaOASIS, SolanaSeed, SolanaAddress)]
    public void APrivateKeyGivesTheChainsOwnAddress(ProviderType chain, string privateKey, string address)
        => Assert.Equal(address, ChainAddress.FromPrivateKey(chain, privateKey, Bitcoin)?.Address);

    [Theory]
    [InlineData(ProviderType.EthereumOASIS, PublicKey, EvmAddress)]
    [InlineData(ProviderType.EthereumOASIS, CompressedPublicKey, EvmAddress)]
    [InlineData(ProviderType.EthereumOASIS, EvmAddress, EvmAddress)]
    [InlineData(ProviderType.TRONOASIS, PublicKey, TronAddress)]
    [InlineData(ProviderType.BitcoinOASIS, CompressedPublicKey, "1FB3WSwtExGLQUmNp4AQF66tAwAQp6igW3")]
    [InlineData(ProviderType.BitcoinOASIS, PublicKey, "1K4M2cTc1bRUC43HSTkmWbhi2ZJkhYXW9H")]
    [InlineData(ProviderType.SolanaOASIS, SolanaAddress, SolanaAddress)]
    public void APublicKeyGivesTheChainsOwnAddress(ProviderType chain, string publicKey, string address)
        => Assert.Equal(address, ChainAddress.FromPublicKey(chain, publicKey, Bitcoin)?.Address);

    [Fact]
    public void ABitcoinKeyAlsoGivesItsNestedSegwitAddress()
        => Assert.Equal("36WJjPWBv8vhG8Wd4eBZwXGtyVr1Gw7g77", ChainAddress.FromPrivateKey(ProviderType.BitcoinOASIS, ExampleKey, Bitcoin)?.AddressSegwitP2SH);

    [Theory]
    [InlineData(ProviderType.EthereumOASIS, "")]
    [InlineData(ProviderType.EthereumOASIS, "not a key")]
    [InlineData(ProviderType.EthereumOASIS, "0000000000000000000000000000000000000000000000000000000000000000")]
    [InlineData(ProviderType.SolanaOASIS, ExampleKey)]
    [InlineData(ProviderType.CardanoOASIS, ExampleKey)]
    public void AKeyThatCannotBeReadForTheChainGivesNoAddress(ProviderType chain, string privateKey)
        => Assert.Null(ChainAddress.FromPrivateKey(chain, privateKey, Bitcoin));

    [Fact]
    public void AnOlderWalletThatHoldsAScriptIsReadAsItsRealAddressAndIsNotChanged()
    {
        string script = new PubKey(CompressedPublicKey).Hash.ScriptPubKey.ToHex();
        var wallet = new ProviderWallet { ProviderType = ProviderType.EthereumOASIS, PublicKey = CompressedPublicKey, WalletAddress = script };

        Assert.Equal(EvmAddress, ChainAddress.Of(wallet, Bitcoin));
        Assert.True(WalletManager.IsAddressOf(wallet, EvmAddress.ToLowerInvariant(), Bitcoin));
        Assert.Equal(script, wallet.WalletAddress);

        // No rule for the chain: the stored text is all there is.
        wallet.ProviderType = ProviderType.CardanoOASIS;
        Assert.Equal(script, ChainAddress.Of(wallet, Bitcoin));
    }

    public static TheoryData<ProviderType, string, string, string> LibrarySignatures => new()
    {
        { ProviderType.EthereumOASIS, "0x2c7536E3605D9C16a7a3D7b1898e529396a65c23", "1", "0xf12271dfeba59cd46601d9cab8de2c46174aff5bfcaf379631998c9f35bf22d34902d8fc2b791c1d142fba6bc800a72762745ee35c41b15599d0fffc7ea9c4d51b" },
        { ProviderType.TRONOASIS, "TE2H9hWjzYdwzDFRJfx9BFhr4MmjH1CHaz", "mainnet", "0x76f2c792ab070567e74bbb02f0d4457d3d71b9b7a5f764b20099c35256efa05767aee4c2bf900368ea58e0a19eb6f5aa0fedf281026ee06960f4f03dcaa7e7b81b" },
        { ProviderType.SolanaOASIS, "9fijMemJYwXS5QD85Qxsq7iKqvSebgb6LvpGftgkeigk", "mainnet", "3dJ5Ks2VjxVPgt1EwctkwwJMNDUEDQhcFvb7fpEi8mRxavHCLhaVRAHxEqBCaGytib3LDgdvtyVNjuyRhTMzDLbx" },
        { ProviderType.SolanaOASIS, "9fijMemJYwXS5QD85Qxsq7iKqvSebgb6LvpGftgkeigk", "mainnet", "g1U49FGH/PRq+MIZxDp1u9tN8wlIwebXLkaJrC/wwVzIT/to5GAXVVIlmHEyOqekKiPQXsSExkWkgcyoR/XzBw==" },
        { ProviderType.BitcoinOASIS, "1FB3WSwtExGLQUmNp4AQF66tAwAQp6igW3", "mainnet", "Hx5VUAIDjXQJ+gzdus2vvKn5wVgbsnuYBtVdeBQH0m9dDXHTPnDZ+DEmXzKHAmM9tklPFSRXFM8/xFdQkq6mm2U=" },
        { ProviderType.BitcoinOASIS, "1K4M2cTc1bRUC43HSTkmWbhi2ZJkhYXW9H", "mainnet", "HBEYmLlMr28iEY1ZNqNvCzEDUVks/BX83MMvgP6U7hBmF3WWTkV2q0D8d8hHsQO+eHxaK02qGkf3rMR1DoFJH3I=" },
        { ProviderType.BitcoinOASIS, "36WJjPWBv8vhG8Wd4eBZwXGtyVr1Gw7g77", "mainnet", "IyqoPkKUQ4FGf6zfjjtOgnnG2pYnUe2FNYFEui2wMoJwLExS0w/5lbAbVva+ynwHKpfV+PITN/sYv4xhQJiD1ww=" },
        { ProviderType.BitcoinOASIS, "36WJjPWBv8vhG8Wd4eBZwXGtyVr1Gw7g77", "mainnet", "HyqoPkKUQ4FGf6zfjjtOgnnG2pYnUe2FNYFEui2wMoJwLExS0w/5lbAbVva+ynwHKpfV+PITN/sYv4xhQJiD1ww=" },
        { ProviderType.BitcoinOASIS, "bc1qnduq8yy8h4nr7g9vuuglzklqatmaquq9ac42k2", "mainnet", "KEHQjeDsBuZS3P631uNFRyFe+2aLCxHhGizYKyGcra1+TedEc3ZtccU1yQtCMYgZCClaXAg/gHTNaAPJJODcrSk=" },
        { ProviderType.BitcoinOASIS, "bc1qnduq8yy8h4nr7g9vuuglzklqatmaquq9ac42k2", "mainnet", "IEHQjeDsBuZS3P631uNFRyFe+2aLCxHhGizYKyGcra1+TedEc3ZtccU1yQtCMYgZCClaXAg/gHTNaAPJJODcrSk=" },
    };

    private static WalletLinkProof Proof(ProviderType chain, string address, string chainId, string signature) => new()
    {
        AvatarId = Avatar, ProviderType = chain, Address = address, Origin = "https://oasisomniverse.one", ChainId = chainId,
        BitcoinNetwork = chain == ProviderType.BitcoinOASIS ? "mainnet" : null, Nonce = "00112233445566778899aabbccddeeff",
        IssuedAt = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc), ExpiresAt = new DateTime(2026, 12, 23, 12, 5, 0, DateTimeKind.Utc), Signature = signature
    };

    private static ProviderWallet WalletWith(WalletLinkProof proof) => new()
    {
        AvatarId = Avatar, ProviderType = proof.ProviderType, WalletAddress = proof.Address, MetaData = new() { [WalletLinkProof.MetaDataKey] = proof.ToJson() }
    };

    [Fact]
    public void TheTextToSignIsExactlyTheDocumentedOne()
        => Assert.Equal("oasisomniverse.one wants you to sign in with your Ethereum account:\n0x2c7536E3605D9C16a7a3D7b1898e529396a65c23\n\nLink this wallet to OASIS avatar 7d3c1f0a-5b1e-4c55-9a63-0f3c2b8e4d10. This proves you control the address. It does not move funds or give anyone permission to spend them.\n\nURI: https://oasisomniverse.one\nVersion: 1\nChain ID: 1\nNonce: 00112233445566778899aabbccddeeff\nIssued At: 2026-12-23T12:00:00Z\nExpiration Time: 2026-12-23T12:05:00Z\nRequest ID: EthereumOASIS", Proof(ProviderType.EthereumOASIS, EvmAddress, "1", null).Message);

    [Theory]
    [MemberData(nameof(LibrarySignatures))]
    public void ASignatureMadeByTheChainsOwnLibraryProvesTheWallet(ProviderType chain, string address, string chainId, string signature)
    {
        ProviderWallet wallet = WalletWith(Proof(chain, address, chainId, signature));

        Assert.True(KeyManager.IsWalletControlProven(wallet));
        Assert.True(KeyManager.IsWalletControlProvenFor(wallet, Avatar));
        Assert.False(KeyManager.CanOasisSign(wallet));
        Assert.True(WalletManager.IsAddressOnlyWallet(wallet));
    }

    // Every part of the text, and the wallet it is stored on, must be the one that was signed.
    [Theory]
    [MemberData(nameof(LibrarySignatures))]
    public void AProofIsWorthNothingWhenAnythingInItIsChanged(ProviderType chain, string address, string chainId, string signature)
    {
        void Refused(Action<WalletLinkProof> change)
        {
            WalletLinkProof proof = Proof(chain, address, chainId, signature);
            change(proof);
            ProviderWallet changed = WalletWith(proof);
            changed.AvatarId = proof.AvatarId;
            Assert.False(KeyManager.IsWalletControlProven(changed));
        }

        Refused(x => x.AvatarId = Guid.NewGuid());
        Refused(x => x.Origin = "https://example.test");
        Refused(x => x.ChainId = "5");
        Refused(x => x.Nonce = "ffeeddccbbaa99887766554433221100");
        Refused(x => x.ExpiresAt = x.ExpiresAt.AddYears(1));
        Refused(x => x.Signature = null);
        Refused(x => x.Signature = "0x" + new string('0', 130));

        ProviderWallet moved = WalletWith(Proof(chain, address, chainId, signature));
        moved.AvatarId = Guid.NewGuid();
        Assert.False(KeyManager.IsWalletControlProven(moved), "another avatar's copy of the wallet");

        ProviderWallet otherAddress = WalletWith(Proof(chain, address, chainId, signature));
        otherAddress.WalletAddress = "0x0000000000000000000000000000000000000001";
        Assert.False(KeyManager.IsWalletControlProven(otherAddress), "the proof next to another address");

        ProviderWallet otherKey = WalletWith(Proof(chain, address, chainId, signature));
        otherKey.PublicKey = new NBitcoin.Key().PubKey.ToHex();
        Assert.False(KeyManager.IsWalletControlProven(otherKey), "someone else's public key next to a proven address");
    }

    [Fact]
    public void AProofForAnotherAvatarDoesNotCountForTheOneThatListsTheWallet()
    {
        ProviderWallet copied = WalletWith(Proof(ProviderType.EthereumOASIS, EvmAddress, "1", "0xf12271dfeba59cd46601d9cab8de2c46174aff5bfcaf379631998c9f35bf22d34902d8fc2b791c1d142fba6bc800a72762745ee35c41b15599d0fffc7ea9c4d51b"));

        Assert.True(KeyManager.IsWalletControlProven(copied));
        Assert.False(KeyManager.IsWalletControlProvenFor(copied, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(ProviderType.EthereumOASIS, EvmAddress, true)]
    [InlineData(ProviderType.EthereumOASIS, "0x2C7536E3605D9C16a7a3D7b1898e529396a65c23", false)]
    [InlineData(ProviderType.EthereumOASIS, TronAddress, false)]
    [InlineData(ProviderType.TRONOASIS, TronAddress, true)]
    [InlineData(ProviderType.TRONOASIS, TronAddress + "1", false)]
    [InlineData(ProviderType.SolanaOASIS, SolanaAddress, true)]
    [InlineData(ProviderType.SolanaOASIS, SolanaAddress + "\nURI: https://example.test", false)]
    [InlineData(ProviderType.BitcoinOASIS, "bc1qnduq8yy8h4nr7g9vuuglzklqatmaquq9ac42k2", true)]
    [InlineData(ProviderType.BitcoinOASIS, "tb1qw508d6qejxtdg4y5r3zarvary0c5xw7kxpjzsx", false)]
    public void OnlyAWellFormedAddressOfTheChainIsAccepted(ProviderType chain, string address, bool expected)
        => Assert.Equal(expected, ChainAddress.IsWellFormed(chain, address, Bitcoin));
}
