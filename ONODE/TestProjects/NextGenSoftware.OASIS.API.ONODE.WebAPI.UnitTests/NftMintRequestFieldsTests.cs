using System.Linq;
using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>
    /// The WEB6 mint tools send their JSON straight to WEB4's mint routes, which ignore a field they do not have. So every
    /// field a mint takes has to be on the route's request.
    /// </summary>
    public class NftMintRequestFieldsTests
    {
        // Web3NFTs: a list of interfaces, which no JSON request could ever carry. Amount: fungible tokens only.
        // PlacedByAvatarId: always the minter.
        private static readonly string[] NotOnTheRoute = { "Web3NFTs", "Amount", "PlacedByAvatarId" };

        private static string[] Names<T>() => typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(x => x.Name).Distinct().ToArray();

        [Fact]
        public void TheMintRouteTakesEveryFieldOfAMint() =>
            Names<MintWeb4NFTRequest>().Except(NotOnTheRoute).Except(Names<Models.NFT.MintNFTTransactionRequest>())
                .Should().BeEmpty();

        [Fact]
        public void TheMintAndPlaceRouteTakesEveryFieldOfAGeoMint() =>
            Names<MintAndPlaceWeb4GeoSpatialNFTRequest>().Except(NotOnTheRoute)
                .Except(Names<Models.NFT.MintAndPlaceGeoSpatialNFTRequest>()).Should().BeEmpty();
    }
}
