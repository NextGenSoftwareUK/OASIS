using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.EASOASIS.UnitTests
{
    [TestClass]
    public class EASOASISTests
    {
        private const string NoStore = "EASOASIS_NO_RECORD_STORE";
        private const string Owner = "2f0b8c1e-7d6a-4b3c-9e21-5a4f3d2c1b0a";
        private static readonly string[] Uids = { "0x" + new string('a', 64), "0x" + new string('b', 64), "0x" + new string('c', 64) };

        private static string Catalogue(string origin = "https://easscan.org/graphql", string[] uids = null, string extra = "") =>
            $"{{\"schema\":1,\"origin\":\"{origin}\",\"sourceOwner\":\"{Owner}\",\"uids\":[\"{string.Join("\",\"", uids ?? Uids)}\"]{extra}}}";

        [TestMethod]
        public void Declares_eas_network_provider()
        {
            var provider = new EASOASIS("http://127.0.0.1:1");
            Assert.AreEqual(ProviderType.EASOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Unreachable_graphql_endpoint_fails_activation()
        {
            var result = await new EASOASIS("http://127.0.0.1:1").ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
        }

        [TestMethod]
        public async Task Record_operations_report_no_record_store()
        {
            var provider = new EASOASIS("http://127.0.0.1:1");
            Assert.AreEqual(NoStore, (await provider.SaveHolonAsync(new Holon())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.LoadHolonAsync("0xabc")).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.SaveAvatarAsync(new Avatar())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.LoadAvatarAsync(Guid.NewGuid())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.DeleteHolonAsync(Guid.NewGuid())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.ImportAsync(new[] { new Holon() })).ErrorCode);
        }

        [TestMethod]
        public void Attestation_catalogue_accepts_three_canonical_uids()
        {
            using var source = EasAttestationQuerySource.FromJson(Catalogue());
            Assert.AreEqual(ProviderType.EASOASIS, source.QueryProviderType);
            Assert.IsFalse(source.IsProviderActivated);
        }

        [TestMethod]
        public void Attestation_catalogue_rejects_wrong_origin_count_case_and_duplicates()
        {
            Assert.ThrowsException<ArgumentException>(() => EasAttestationQuerySource.FromJson(Catalogue(origin: "https://example.org/graphql")));
            Assert.ThrowsException<ArgumentException>(() => EasAttestationQuerySource.FromJson(Catalogue(uids: new[] { Uids[0], Uids[1] })));
            Assert.ThrowsException<ArgumentException>(() => EasAttestationQuerySource.FromJson(Catalogue(uids: new[] { Uids[0], Uids[1], "0x" + new string('C', 64) })));
            Assert.ThrowsException<ArgumentException>(() => EasAttestationQuerySource.FromJson(Catalogue(uids: new[] { Uids[0], Uids[0], Uids[1] })));
        }

        [TestMethod]
        public void Attestation_catalogue_rejects_unknown_fields()
        {
            Assert.ThrowsException<System.Text.Json.JsonException>(() => EasAttestationQuerySource.FromJson(Catalogue(extra: ",\"apiKey\":\"x\"")));
        }

        /// <summary>The real EASScan GraphQL endpoint must activate the provider (it answers 400 to a bare GET).</summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_easscan_graphql_activates()
        {
            var result = await new EASOASIS().ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }
    
    [TestMethod]
    public void NearMe_ReportsNoRecordStoreInsteadOfAnEmptySuccess()
    {
        var p = new EASOASIS("http://127.0.0.1:1");
        var avatars = p.GetAvatarsNearMe(0, 0, 1000);
        var holons = p.GetHolonsNearMe(0, 0, 1000);
        Assert.IsTrue(avatars.IsError); Assert.AreEqual("EASOASIS_NO_RECORD_STORE", avatars.ErrorCode);
        Assert.IsTrue(holons.IsError); Assert.AreEqual("EASOASIS_NO_RECORD_STORE", holons.ErrorCode);
    }
}
}
