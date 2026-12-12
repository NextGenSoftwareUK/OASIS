using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.LensOASIS.IntegrationTests
{
    /// <summary>Keyless reads against the public Lens v3 API (api.lens.xyz), using the long-lived lens/stani account.</summary>
    [TestClass]
    public class LensV3PublicReadTests
    {
        static readonly LensOASIS Lens = new LensOASIS();

        [TestMethod]
        public async Task AccountByUsernameAndAddressAgree()
        {
            var byName = await Lens.LoadAvatarByUsernameAsync("lens/stani");
            Assert.IsFalse(byName.IsError, byName.Message);
            Assert.AreEqual("stani", byName.Result.Username);
            string address = byName.Result.ProviderUniqueStorageKey[ProviderType.LensOASIS];
            var byAddress = await Lens.LoadAvatarByProviderKeyAsync(address);
            Assert.IsFalse(byAddress.IsError, byAddress.Message);
            Assert.AreEqual("stani", byAddress.Result.Username);
        }

        [TestMethod]
        public async Task PostsForAccountLoadIndividually()
        {
            string address = (await Lens.LoadAvatarByUsernameAsync("stani")).Result.ProviderUniqueStorageKey[ProviderType.LensOASIS];
            var posts = await Lens.LoadHolonsForParentAsync(address);
            Assert.IsFalse(posts.IsError, posts.Message);
            Assert.IsTrue(posts.Result.Any());
            Assert.IsTrue(posts.Result.All(p => (string)p.MetaData["AuthorAddress"] == address));
            string id = posts.Result.First().ProviderUniqueStorageKey[ProviderType.LensOASIS];
            var one = await Lens.LoadHolonAsync(id);
            Assert.IsFalse(one.IsError, one.Message);
            Assert.AreEqual(id, one.Result.ProviderUniqueStorageKey[ProviderType.LensOASIS]);
        }

        [TestMethod]
        public async Task FeedsAndNearMeReturnResults()
        {
            var holons = await Lens.LoadAllHolonsAsync();
            Assert.IsFalse(holons.IsError, holons.Message);
            Assert.AreEqual(50, holons.Result.Count());
            var avatars = await Lens.LoadAllAvatarsAsync();
            Assert.IsFalse(avatars.IsError, avatars.Message);
            Assert.AreEqual(50, avatars.Result.Count());
            var near = Lens.GetHolonsNearMe(0, 0, 20_100_000, HolonType.All); // half the earth: every positioned post
            Assert.IsFalse(near.IsError, near.Message);
            Assert.IsTrue(near.Result.All(h => h.MetaData.ContainsKey("Latitude")));
        }
    }
}
