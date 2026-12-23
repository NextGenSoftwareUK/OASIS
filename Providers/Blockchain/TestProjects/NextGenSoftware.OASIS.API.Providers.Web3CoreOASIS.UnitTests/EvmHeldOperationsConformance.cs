using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

// The avatar-collection, provider-key, export and delete-by-selector operations that the shared storage suite does not call.
// Runs against the same local EVM, for the providers whose methods hand these calls to the shared EVM storage.
internal static class EvmHeldOperationsConformance
{
    public static readonly string[] Providers =
        { "BiconomyOASIS", "EASOASIS", "PolygonIDOASIS", "PimlicoOASIS", "XMTPOASIS", "ZeroDevOASIS", "OrionProtocolOASIS", "ChainLinkOASIS",
          "GelatoNetworkOASIS", "ZkSyncSSOOASIS", "BittensorOASIS", "RitualOASIS", "EigenLayerOASIS", "LitProtocolOASIS", "StoryProtocolOASIS", "ChainlinkFunctionsOASIS", "ConnextOASIS", "BaseOASIS" };

    public static async Task RunAsync(IOASISStorageProvider p, string name, bool sync)
    {
        if (!p.IsProviderActivated) Assert.IsFalse((await p.ActivateProviderAsync()).IsError, name + " activation");
        static T Ok<T>(OASISResult<T> r, string step) { Assert.IsFalse(r.IsError, step + ": " + r.Message); Assert.IsNotNull(r.Result, step + ": empty result"); return r.Result; }

        async Task<(Guid Id, string Username, string Email, Guid HolonId)> Seed(string tag)
        {
            var id = Guid.NewGuid(); var username = $"held-{tag}-{id:N}"; var email = username + "@example.invalid"; var holonId = Guid.NewGuid();
            var avatar = new Avatar { Id = id, Username = username, Email = email, FirstName = username, IsActive = true };
            var geo = tag == "a" ? ("51.5000", "-0.1200") : ("-33.9000", "151.2000"); // a: London, b: Sydney
            avatar.MetaData["Latitude"] = geo.Item1; avatar.MetaData["Longitude"] = geo.Item2;
            var detail = new AvatarDetail { Id = id, Username = username, Email = email, Karma = 5, XP = 9 };
            var holon = new Holon { Id = holonId, Name = username + "-holon", CreatedByAvatarId = id };
            holon.MetaData["Latitude"] = geo.Item1; holon.MetaData["Longitude"] = geo.Item2;
            Assert.IsFalse((sync ? p.SaveAvatar(avatar) : await p.SaveAvatarAsync(avatar)).IsError, "seed avatar");
            Assert.IsFalse((sync ? p.SaveAvatarDetail(detail) : await p.SaveAvatarDetailAsync(detail)).IsError, "seed detail");
            Assert.IsFalse((sync ? p.SaveHolon(holon, continueOnError: false) : await p.SaveHolonAsync(holon, continueOnError: false)).IsError, "seed holon");
            return (id, username, email, holonId);
        }

        var a = await Seed("a");
        var b = await Seed("b");
        try
        {
            Assert.IsTrue(Ok<IEnumerable<IAvatar>>(sync ? p.LoadAllAvatars() : await p.LoadAllAvatarsAsync(), "LoadAllAvatars").Any(x => x.Id == a.Id), "LoadAllAvatars lists the saved avatar");
            Assert.IsTrue(Ok<IEnumerable<IAvatarDetail>>(sync ? p.LoadAllAvatarDetails() : await p.LoadAllAvatarDetailsAsync(), "LoadAllAvatarDetails").Any(x => x.Id == a.Id), "LoadAllAvatarDetails lists the saved detail");
            Assert.AreEqual(a.Id, Ok<IAvatar>(sync ? p.LoadAvatarByProviderKey(a.Id.ToString()) : await p.LoadAvatarByProviderKeyAsync(a.Id.ToString()), "LoadAvatarByProviderKey").Id);
            Assert.IsTrue(Ok<IEnumerable<IHolon>>(sync ? p.ExportAll() : await p.ExportAllAsync(), "ExportAll").Any(x => x.Id == a.HolonId), "ExportAll includes the saved holon");
            Assert.IsTrue(Ok<IEnumerable<IHolon>>(sync ? p.ExportAllDataForAvatarByEmail(a.Email) : await p.ExportAllDataForAvatarByEmailAsync(a.Email), "ExportAllDataForAvatarByEmail").Any(x => x.Id == a.HolonId));
            Assert.IsTrue(Ok<IEnumerable<IHolon>>(sync ? p.ExportAllDataForAvatarByUsername(a.Username) : await p.ExportAllDataForAvatarByUsernameAsync(a.Username), "ExportAllDataForAvatarByUsername").Any(x => x.Id == a.HolonId));
            Assert.IsFalse(Ok<IEnumerable<IHolon>>(sync ? p.ExportAllDataForAvatarByEmail(a.Email) : await p.ExportAllDataForAvatarByEmailAsync(a.Email), "export scope").Any(x => x.Id == b.HolonId), "an avatar's export holds only its own holons");

            // Nearby lookups are public methods of each provider (not on the storage interface). London microdegrees, 5 km radius.
            static T Near<T>(IOASISStorageProvider provider, string method, params object[] args) where T : class
            {
                var m = provider.GetType().GetMethods().Single(x => x.Name == method && x.GetParameters().Length == args.Length);
                return (T)m.Invoke(provider, args)!;
            }
            var nearAvatars = Ok<IEnumerable<IAvatar>>(Near<OASISResult<IEnumerable<IAvatar>>>(p, "GetAvatarsNearMe", 51500000L, -120000L, 5000), "GetAvatarsNearMe");
            Assert.IsTrue(nearAvatars.Any(x => x.Id == a.Id), "GetAvatarsNearMe finds the nearby avatar");
            Assert.IsFalse(nearAvatars.Any(x => x.Id == b.Id), "GetAvatarsNearMe leaves out the distant avatar");
            var nearHolons = Ok<IEnumerable<IHolon>>(Near<OASISResult<IEnumerable<IHolon>>>(p, "GetHolonsNearMe", 51500000L, -120000L, 5000, HolonType.All), "GetHolonsNearMe");
            Assert.IsTrue(nearHolons.Any(x => x.Id == a.HolonId), "GetHolonsNearMe finds the nearby holon");
            Assert.IsFalse(nearHolons.Any(x => x.Id == b.HolonId), "GetHolonsNearMe leaves out the distant holon");
            var query = new Core.Objects.Search.SearchParams { SearchOnlyForCurrentAvatar = false,
                SearchGroups = new() { new Core.Objects.Search.SearchTextGroup { SearchQuery = a.Username + "-holon", SearchHolons = true, HolonType = HolonType.All } } };
            var found = Ok<ISearchResults>(sync ? p.Search(query) : await p.SearchAsync(query), "Search");
            Assert.IsTrue(found.SearchResultHolons.Any(x => x.Id == a.HolonId), "Search finds the saved holon");
            Assert.IsFalse(found.SearchResultHolons.Any(x => x.Id == b.HolonId), "Search does not return other holons");
            Assert.IsTrue(Ok<bool>(sync ? p.DeleteAvatarByEmail(a.Email, softDelete: false) : await p.DeleteAvatarByEmailAsync(a.Email, softDelete: false), "DeleteAvatarByEmail"));
            Assert.IsTrue((sync ? p.LoadAvatarByEmail(a.Email) : await p.LoadAvatarByEmailAsync(a.Email)).IsError, "deleted avatar must not load by email");
            Assert.IsTrue(Ok<bool>(sync ? p.DeleteAvatarByUsername(b.Username, softDelete: false) : await p.DeleteAvatarByUsernameAsync(b.Username, softDelete: false), "DeleteAvatarByUsername"));
            Assert.IsTrue((sync ? p.LoadAvatarByUsername(b.Username) : await p.LoadAvatarByUsernameAsync(b.Username)).IsError, "deleted avatar must not load by username");
        }
        finally
        {
            foreach (var holonId in new[] { a.HolonId, b.HolonId })
                _ = sync ? p.DeleteHolon(holonId) : await p.DeleteHolonAsync(holonId);
        }
    }
}
