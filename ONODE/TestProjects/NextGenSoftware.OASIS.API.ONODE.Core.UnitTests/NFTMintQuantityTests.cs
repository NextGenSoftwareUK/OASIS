using System.Reflection;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.Utilities;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

[Collection("NFT provider registry")]
public sealed class NFTMintQuantityTests
{
    [Fact]
    public void HederaMintAndDeliveryKeepTheOriginalMemoWithinTheNativeByteLimit()
    {
        const ProviderType chain = ProviderType.HashgraphOASIS;
        var prefix = new string('x', 140);
        foreach (var input in new[] { null, "", "note", new string('a', 100), new string('é', 50) })
        {
            Assert.True(NFTManager.TryBuildMintMemo(chain, input, prefix, out var memo));
            Assert.Equal(input ?? "", memo);
        }
        foreach (var input in new[] { new string('a', 101), new string('é', 50) + "a", "\0", "\ud800" })
            Assert.False(NFTManager.TryBuildMintMemo(chain, input, prefix, out _));
        Assert.True(NFTManager.TryBuildMintMemo(ProviderType.EthereumOASIS, "note", prefix, out var original));
        Assert.Equal(prefix + "note", original);
    }

    [Fact]
    public void OnlyAnExplicitPreDispatchCollectionRejectionIsSafeToCorrect()
    {
        const ProviderType chain = ProviderType.EthereumOASIS;
        var response = new Mock<IWeb3NFTTransactionResponse>();
        var rejected = new OASISResult<IWeb3NFTTransactionResponse>(response.Object)
        {
            IsError = true,
            ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID",
            Exception = new ArgumentException("The explicit NFT collection does not support ERC-1155.")
        };
        Assert.True(NFTManager.IsUnsupportedMintCollection(chain, 0, rejected));
        Assert.False(NFTManager.IsUnsupportedMintCollection(chain, 1, rejected));
        Assert.False(NFTManager.IsUnsupportedMintCollection(ProviderType.SolanaOASIS, 0, rejected));
        rejected.ErrorCode = null;
        Assert.False(NFTManager.IsUnsupportedMintCollection(chain, 0, rejected));
        rejected.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
        response.SetupGet(x => x.TransactionResult).Returns("original");
        Assert.False(NFTManager.IsUnsupportedMintCollection(chain, 0, rejected));
    }

    [Theory]
    [InlineData(NFTOffChainMetaType.IPFS, ProviderType.IPFSOASIS, ProviderType.Default)]
    [InlineData(NFTOffChainMetaType.Arweave, ProviderType.ArweaveOASIS, ProviderType.Default)]
    [InlineData(NFTOffChainMetaType.Pinata, ProviderType.PinataOASIS, ProviderType.Default)]
    [InlineData(NFTOffChainMetaType.OASIS, ProviderType.LocalFileOASIS, ProviderType.LocalFileOASIS)]
    [InlineData(NFTOffChainMetaType.OASIS, ProviderType.None, ProviderType.Default)]
    public void ExternalMetadataDoesNotChangeTheMintRecordStore(NFTOffChainMetaType metadata,
        ProviderType storage, ProviderType expected)
    {
        Assert.Equal(expected, NFTManager.MintRecordProvider(metadata, storage));
    }

    [Theory]
    [InlineData(ProviderType.EthereumOASIS, NFTStandardType.ERC721)]
    [InlineData(ProviderType.EthereumOASIS, NFTStandardType.ERC1155)]
    [InlineData(ProviderType.TRONOASIS, NFTStandardType.TRC721)]
    [InlineData(ProviderType.SolanaOASIS, NFTStandardType.SPL)]
    public void GeneratesOwnedMetadataWithAnOptionalImage(ProviderType provider, NFTStandardType standard)
    {
        var manager = new NFTManager((IOASISStorageProvider)null!, Guid.NewGuid(), new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var request = new MintWeb4NFTRequest
        {
            Title = "Owned metadata fixture",
            Description = "NFT without an optional image",
            OnChainProvider = new EnumValue<ProviderType>(provider),
            ImageUrl = null,
            NumberToMint = 1
        };

        using var metadata = JsonDocument.Parse(manager.CreateMetaDataJson(request, standard));
        string titleField = standard == NFTStandardType.SPL ? "name" : "title";
        Assert.Equal(request.Title, metadata.RootElement.GetProperty(titleField).GetString());
        Assert.Equal(request.Description, metadata.RootElement.GetProperty("description").GetString());
        Assert.Equal(JsonValueKind.Null, metadata.RootElement.GetProperty("image").ValueKind);
    }

    [Fact]
    public void GeoMintPreservesAnExplicitNativeCollection()
    {
        var manager = new NFTManager((IOASISStorageProvider)null!, Guid.NewGuid(), new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var request = new NextGenSoftware.OASIS.API.Core.Objects.NFT.Request.MintAndPlaceWeb4GeoSpatialNFTRequest
        { CollectionPublicKey = "0x1111111111111111111111111111111111111111" };
        var convert = typeof(NFTManager).GetMethod("CreateMintWeb4NFTTransactionRequest", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var converted = Assert.IsAssignableFrom<IMintWeb4NFTRequest>(convert.Invoke(manager, new object[] { request }));
        Assert.Equal(request.CollectionPublicKey, converted.CollectionPublicKey);
    }

    [Fact]
    public async Task Erc1155MintWithoutCollectionFailsBeforeProviderAccess()
    {
        var manager = new NFTManager((IOASISStorageProvider)null!, Guid.NewGuid(), new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var request = new MintWeb4NFTRequest {
            NumberToMint = 1, MintedByAvatarId = Guid.NewGuid(), SendToAddressAfterMinting = "0x2222222222222222222222222222222222222222",
            OnChainProvider = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EthereumOASIS),
            OffChainProvider = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MongoDBOASIS),
            NFTStandardType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.NFTStandardType>(NextGenSoftware.OASIS.API.Core.Enums.NFTStandardType.ERC1155),
            NFTOffChainMetaType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.NFTOffChainMetaType>(NextGenSoftware.OASIS.API.Core.Enums.NFTOffChainMetaType.OASIS),
        };
        var result = await manager.MintNftAsync(request);
        Assert.True(result.IsError);
        Assert.Contains("ERC-1155 mint requires an explicit compatible collection contract", result.Message);
    }

    [Theory]
    [InlineData(ProviderType.SolanaOASIS, NFTStandardType.SPL, "abcdefghijklmnopqrstuvwxyz1234567", "Metaplex names and symbols")]
    [InlineData(ProviderType.HashgraphOASIS, NFTStandardType.HederaHTS, "Owned NFT", "native NFT collection token ID")]
    [InlineData(ProviderType.TRONOASIS, NFTStandardType.TRC721, "Owned NFT", "explicit uint256 token ID")]
    [InlineData(ProviderType.TRONOASIS, NFTStandardType.ERC721, "Owned NFT", "requires the native TRC721")]
    public async Task InvalidNativeMintFailsBeforeProviderAccess(ProviderType provider, NFTStandardType standard, string title, string error)
    {
        var manager = new NFTManager((IOASISStorageProvider)null!, Guid.NewGuid(), new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var request = new MintWeb4NFTRequest
        {
            Title = title,
            NumberToMint = 1,
            MintedByAvatarId = Guid.NewGuid(),
            OnChainProvider = new EnumValue<ProviderType>(provider),
            OffChainProvider = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS),
            NFTStandardType = new EnumValue<NFTStandardType>(standard),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.OASIS)
        };
        var result = await manager.MintNftAsync(request);
        Assert.True(result.IsError);
        Assert.Contains(error, result.Message);
    }

    [Fact]
    public async Task InvalidFirstEntryStopsBeforeChangingOrProcessingLaterEntry()
    {
        var wizard = Guid.NewGuid();
        // Minting needs a Wizard caller; this one reaches the entry validation.
        NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
        {
            Id = wizard,
            AvatarType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.AvatarType>(NextGenSoftware.OASIS.API.Core.Enums.AvatarType.Wizard)
        };
        var manager = new NFTManager((IOASISStorageProvider)null!, wizard, new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var later = new MintWeb3NFTRequest { NumberToMint = 0 };
        var request = new MintWeb4NFTRequest {
            NumberToMint = 1,
            OnChainProvider = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SuiOASIS),
            OffChainProvider = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.LocalFileOASIS),
            NFTStandardType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.NFTStandardType>(NextGenSoftware.OASIS.API.Core.Enums.NFTStandardType.ERC721),
            NFTOffChainMetaType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.NFTOffChainMetaType>(NextGenSoftware.OASIS.API.Core.Enums.NFTOffChainMetaType.OASIS),
            Web3NFTs = new List<IMintWeb3NFTRequest> { new MintWeb3NFTRequest { NumberToMint = 1 }, later },
        };
        var result = await manager.MintNftAsync(request);
        Assert.True(result.IsError);
        Assert.Contains("SuiObject", result.Message);
        Assert.Equal(0, later.NumberToMint);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(int.MinValue, false)]
    public async Task NonpositiveDefaultCountFailsBeforeRequestExpansion(int count, bool emptyList)
    {
        var manager = new NFTManager((IOASISStorageProvider)null!, Guid.NewGuid(), new NextGenSoftware.OASIS.API.DNA.OASISDNA());
        var request = new MintWeb4NFTRequest { NumberToMint = count, Web3NFTs = emptyList ? new List<IMintWeb3NFTRequest>() : null! };
        var originalList = request.Web3NFTs;
        var result = await manager.MintNftAsync(request);
        Assert.True(result.IsError);
        Assert.Null(result.Result);
        Assert.Contains("NumberToMint", result.Message);
        Assert.Same(originalList, request.Web3NFTs);
        Assert.Equal(count, request.NumberToMint);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(5, 0)]
    [InlineData(10, 0)]
    [InlineData(5, 2)]
    [InlineData(2, 5)]
    public void DefaultRequestExpansionHasExactCountAndPreservesExplicitEntries(int requested, int existing)
    {
        var entries = Enumerable.Range(0, existing).Select(_ => (IMintWeb3NFTRequest)new MintWeb3NFTRequest { NumberToMint = 7 }).ToList();
        var request = new MintWeb4NFTRequest { NumberToMint = requested, Web3NFTs = existing == 0 ? null! : entries.ToList() };
        var method = typeof(NFTManager).GetMethod("ExpandDefaultWeb3MintRequests", BindingFlags.Static | BindingFlags.NonPublic)!;
        method.Invoke(null, new object[] { request });
        Assert.Equal(Math.Max(requested, existing), request.Web3NFTs.Count);
        Assert.All(request.Web3NFTs.Skip(existing), entry => Assert.Equal(1, entry.NumberToMint));
        Assert.Equal(existing * 7 + Math.Max(0, requested - existing), request.Web3NFTs.Sum(entry => entry.NumberToMint!.Value));
        for (var index = 0; index < existing; index++)
        {
            Assert.Same(entries[index], request.Web3NFTs[index]);
            Assert.Equal(7, request.Web3NFTs[index].NumberToMint);
        }
        method.Invoke(null, new object[] { request });
        Assert.Equal(Math.Max(requested, existing), request.Web3NFTs.Count);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    public async Task EachProviderSubmissionMintsOneAndRestoresTheRequest(int? count, int amount)
    {
        var request = new MintWeb3NFTRequest { NumberToMint = count, Amount = amount };
        var response = new OASISResult<IWeb3NFTTransactionResponse>();
        var provider = new Mock<IOASISNFTProvider>(MockBehavior.Strict);
        provider.Setup(x => x.MintNFTAsync(request)).Returns((IMintWeb3NFTRequest actual) =>
        {
            Assert.Equal(1, actual.NumberToMint);
            Assert.Equal(1m, actual.Amount);
            return Task.FromResult(response);
        });

        Assert.Same(response, await Submit(provider.Object, request));
        Assert.Equal(count, request.NumberToMint);
        Assert.Equal(amount, request.Amount);
        provider.Verify(x => x.MintNFTAsync(request), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExceptionRestoresQuantityWithoutRetrying()
    {
        var request = new MintWeb3NFTRequest { NumberToMint = 7, Amount = 7 };
        var provider = new Mock<IOASISNFTProvider>(MockBehavior.Strict);
        provider.Setup(x => x.MintNFTAsync(request)).ThrowsAsync(new TimeoutException("uncertain receipt"));

        await Assert.ThrowsAsync<TimeoutException>(() => Submit(provider.Object, request));

        Assert.Equal(7, request.NumberToMint);
        Assert.Equal(7m, request.Amount);
        provider.Verify(x => x.MintNFTAsync(request), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    private static Task<OASISResult<IWeb3NFTTransactionResponse>> Submit(IOASISNFTProvider provider, IMintWeb3NFTRequest request)
    {
        var method = typeof(NFTManager).GetMethod("MintSingleNFTAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
        return (Task<OASISResult<IWeb3NFTTransactionResponse>>)method.Invoke(null, new object[] { provider, request })!;
    }
}
