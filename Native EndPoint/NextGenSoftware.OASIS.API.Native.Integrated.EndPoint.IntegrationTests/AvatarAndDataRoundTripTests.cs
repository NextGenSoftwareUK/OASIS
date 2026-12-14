using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests
{
    /// <summary>
    /// Real avatar and holon round trips through the native endpoint into the local SQLite store.
    /// </summary>
    [Collection(EndpointCollection.Name)]
    public class AvatarAndDataRoundTripTests
    {
        private readonly LocalStoreEndpointFixture _endpoint;

        public AvatarAndDataRoundTripTests(LocalStoreEndpointFixture endpoint) => _endpoint = endpoint;

        private async Task<IAvatar> RegisterVerifiedAvatarAsync(string tag)
        {
            string unique = Guid.NewGuid().ToString("N").Substring(0, 12);
            OASISResult<IAvatar> registered = await _endpoint.Api.Avatars.RegisterAsync(
                "Mr", "Native", tag, $"{tag}.{unique}@example.test", LocalStoreEndpointFixture.TestPassword, $"{tag}{unique}",
                AvatarType.User, OASISType.OASISBootLoader, suppressVerificationEmail: true);

            registered.IsError.Should().BeFalse(registered.Message);
            registered.Result.Should().NotBeNull();

            OASISResult<bool> verified = await _endpoint.Api.Avatars.VerifyAvatarAsync(registered.Result.Id);
            verified.IsError.Should().BeFalse(verified.Message);

            return registered.Result;
        }

        [Fact]
        public async Task RegisteredAvatar_CanBeLoadedBackFromTheLocalStore()
        {
            IAvatar avatar = await RegisterVerifiedAvatarAsync("Load");

            OASISResult<IAvatar> loaded = await _endpoint.Api.Avatars.LoadAvatarAsync(avatar.Id);

            loaded.IsError.Should().BeFalse(loaded.Message);
            loaded.Result.Id.Should().Be(avatar.Id);
            loaded.Result.Username.Should().Be(avatar.Username);
        }

        [Fact]
        public async Task LogAvatarIntoOASISManagers_WithTheCorrectPassword_Authenticates()
        {
            IAvatar avatar = await RegisterVerifiedAvatarAsync("Auth");

            OASISResult<IAvatar> login = await _endpoint.Api.LogAvatarIntoOASISManagersAsync(avatar.Username, LocalStoreEndpointFixture.TestPassword);

            login.IsError.Should().BeFalse(login.Message);
            login.Result.Id.Should().Be(avatar.Id);
        }

        [Fact]
        public async Task LogAvatarIntoOASISManagers_WithAWrongPassword_ReturnsAnErrorResultAndNoAvatar()
        {
            IAvatar avatar = await RegisterVerifiedAvatarAsync("Wrong");

            OASISResult<IAvatar> login = await _endpoint.Api.LogAvatarIntoOASISManagersAsync(avatar.Username, "not-the-password");

            login.IsError.Should().BeTrue();
            login.Result.Should().BeNull();
        }

        [Fact]
        public async Task Holon_SavedThroughTheDataManager_IsLoadedBackWithTheSameFields()
        {
            IAvatar avatar = await RegisterVerifiedAvatarAsync("Holon");
            OASISResult<IAvatar> login = await _endpoint.Api.LogAvatarIntoOASISManagersAsync(avatar.Username, LocalStoreEndpointFixture.TestPassword);
            login.IsError.Should().BeFalse(login.Message);

            Holon holon = new Holon { Name = "native-endpoint-roundtrip", Description = "created by the integration test" };
            OASISResult<IHolon> saved = await _endpoint.Api.Data.SaveHolonAsync(holon, avatar.Id, false);

            saved.IsError.Should().BeFalse(saved.Message);
            saved.Result.Id.Should().NotBe(Guid.Empty);

            OASISResult<IHolon> loaded = await _endpoint.Api.Data.LoadHolonAsync(saved.Result.Id);

            loaded.IsError.Should().BeFalse(loaded.Message);
            loaded.Result.Name.Should().Be("native-endpoint-roundtrip");
            loaded.Result.Description.Should().Be("created by the integration test");
        }

        [Fact]
        public async Task LoadingAHolonThatDoesNotExist_ReturnsAnErrorResultInsteadOfThrowing()
        {
            OASISResult<IHolon> loaded = await _endpoint.Api.Data.LoadHolonAsync(Guid.NewGuid());

            loaded.IsError.Should().BeTrue();
            loaded.Result.Should().BeNull();
        }
    }
}
