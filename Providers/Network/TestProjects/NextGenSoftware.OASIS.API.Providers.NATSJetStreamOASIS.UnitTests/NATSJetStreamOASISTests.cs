using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.NATSJetStreamOASIS.UnitTests
{
    [TestClass]
    public class NATSJetStreamOASISTests
    {
        private static readonly Guid Owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid Id1 = Guid.Parse("22222222-2222-2222-2222-222222222222");

        private static string Profile(string endpoint = "tls://nats.example.com:4222", string bucket = "cosmic_public",
            string ids = null, string extra = "")
            => "{\"schema\":1,\"endpoint\":\"" + endpoint + "\",\"bucket\":\"" + bucket + "\",\"sourceOwner\":\"" + Owner +
               "\",\"ids\":" + (ids ?? "[\"" + Id1 + "\"]") + extra + "}";

        [TestMethod]
        public void Constructor_DeclaresStorageProviderWithNetworkCapability()
        {
            var provider = new NATSJetStreamOASIS("nats://127.0.0.1:1", "oasis");
            Assert.AreEqual("NATSJetStreamOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.NATSJetStreamOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Storage, provider.ProviderCategory.Value);
            Assert.IsTrue(provider.ProviderCapabilities.Exists(c => c.Value == ProviderCategory.Network));
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public void Constructor_RequiresServerUrlAndBucket()
        {
            Assert.ThrowsException<ArgumentException>(() => new NATSJetStreamOASIS(" ", "oasis"));
            Assert.ThrowsException<ArgumentException>(() => new NATSJetStreamOASIS("nats://127.0.0.1:1", ""));
        }

        [TestMethod]
        public async Task Activation_AgainstAnUnreachableServer_IsAnError()
        {
            var provider = new NATSJetStreamOASIS("nats://127.0.0.1:1", "oasis");
            var activation = provider.ActivateProviderAsync();
            var finished = await Task.WhenAny(activation, Task.Delay(TimeSpan.FromSeconds(60)));
            Assert.AreSame(activation, finished, "Activation against a closed port must fail promptly.");
            Assert.IsTrue(activation.Result.IsError);
            Assert.IsFalse(activation.Result.Result);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task CosmicQuery_WithoutAPlan_IsRefusedBeforeTouchingTheServer()
        {
            var provider = new NATSJetStreamOASIS("nats://127.0.0.1:1", "oasis");
            var result = await provider.ExecuteCosmicQueryAsync<Holon>(null);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
        }

        [TestMethod]
        public void PublicProfile_ParsesAnExactConfiguration()
        {
            using var profile = NatsPublicCqlProfile.FromJson(Profile(), "reader", "secret");
            Assert.AreEqual(ProviderType.NATSJetStreamOASIS, profile.QueryProviderType);
            Assert.IsFalse(profile.IsProviderActivated);
        }

        [TestMethod]
        public void PublicProfile_RejectsLoopbackAndNonTlsEndpoints()
        {
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile("tls://127.0.0.1:4222")));
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile("nats://nats.example.com:4222")));
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile("tls://user:pw@nats.example.com:4222")));
        }

        [TestMethod]
        public void PublicProfile_RejectsUnknownFieldsBadBucketsAndDuplicateIds()
        {
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile(extra: ",\"extra\":1")));
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile(bucket: "bad bucket!")));
            Assert.ThrowsException<ArgumentException>(() =>
                NatsPublicCqlProfile.FromJson(Profile(ids: "[\"" + Id1 + "\",\"" + Id1 + "\"]")));
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile(ids: "[]")));
        }

        [TestMethod]
        public void PublicProfile_RequiresCredentialsInPairs()
        {
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile(), "reader", null));
            Assert.ThrowsException<ArgumentException>(() => NatsPublicCqlProfile.FromJson(Profile(), null, "secret"));
        }

        [TestMethod]
        public void OwnedSandboxProfile_RequiresTheEnabledSandboxAndAValidFlag()
        {
            Assert.ThrowsException<InvalidOperationException>(() =>
                NatsPublicCqlProfile.FromOwnedSandboxJson(Profile(NatsPublicCqlProfile.OwnedEndpoint, NatsPublicCqlProfile.OwnedBucket),
                    NatsPublicCqlProfile.OwnedReader, new string('a', 43), sandboxEnabled: false));
            Assert.ThrowsException<ArgumentException>(() =>
                NatsPublicCqlProfile.FromConfiguredJson(Profile(), null, null, "yes", sandboxEnabled: true));
            Assert.ThrowsException<ArgumentException>(() =>
                NatsPublicCqlProfile.FromOwnedSandboxJson(Profile(NatsPublicCqlProfile.OwnedEndpoint, NatsPublicCqlProfile.OwnedBucket),
                    "someone-else", new string('a', 43), sandboxEnabled: true));
        }
    }
}
