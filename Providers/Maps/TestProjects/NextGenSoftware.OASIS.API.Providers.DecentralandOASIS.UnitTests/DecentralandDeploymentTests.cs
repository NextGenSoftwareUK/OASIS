using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nethereum.Signer;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.UnitTests
{
    /// <summary>Signed Catalyst deployment: content ids, auth chain, request shape and the three write methods. Throwaway key only. Atlas (Claude).</summary>
    [TestClass]
    public class DecentralandDeploymentTests
    {
        // Private key 0x...01 is a public test vector (never holds funds); its address is fixed.
        private const string ThrowawayKey = "0x0000000000000000000000000000000000000000000000000000000000000001";
        private const string ThrowawayAddress = "0x7e5f4552091a69125d5dfcb7b8c2659029395bdf";

        private sealed class Recorder : HttpMessageHandler
        {
            public HttpStatusCode Status = HttpStatusCode.OK;
            public readonly List<(string Url, string Body)> Requests = new();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add((request.RequestUri.ToString(), request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
                return new HttpResponseMessage(Status) { Content = new StringContent("{\"creationTimestamp\":1}") };
            }
        }

        [TestMethod]
        public void ContentId_OfEmptyContent_IsTheKnownRawSha256Cid()
            => Assert.AreEqual("bafkreihdwdcefgh4dqkjv67uzcmw7ojee6xedzdetojuzjevtenxquvyku", DecentralandContentId.Compute(Array.Empty<byte>()));

        [TestMethod]
        public void Signer_AddressMatchesTheKey_AndAuthChainSignatureRecoversToIt()
        {
            var signer = new DecentralandDeploymentSigner(ThrowawayKey);
            Assert.AreEqual(ThrowawayAddress, signer.Address);
            var chain = signer.AuthChain("bafytest");
            Assert.AreEqual("SIGNER", (string)chain[0]["type"]);
            Assert.AreEqual(ThrowawayAddress, (string)chain[0]["payload"]);
            Assert.AreEqual("ECDSA_SIGNED_ENTITY", (string)chain[1]["type"]);
            var recovered = new EthereumMessageSigner().EncodeUTF8AndEcRecover("bafytest", (string)chain[1]["signature"]);
            Assert.AreEqual(ThrowawayAddress, recovered.ToLowerInvariant());
        }

        [TestMethod]
        public void Entity_IdIsTheContentIdOfItsFile_AndReferencesContentFilesByHash()
        {
            var entity = DecentralandEntity.Build("scene", new[] { "0,0" }, new JObject { ["main"] = "bin/game.js" }, 1700000000000, new Dictionary<string, byte[]> { ["bin/game.js"] = new byte[] { 1, 2, 3 } });
            Assert.AreEqual(DecentralandContentId.Compute(entity.EntityFile), entity.Id);
            var parsed = JObject.Parse(System.Text.Encoding.UTF8.GetString(entity.EntityFile));
            Assert.AreEqual("v3", (string)parsed["version"]);
            Assert.AreEqual("bin/game.js", (string)parsed["content"][0]["file"]);
            Assert.AreEqual(DecentralandContentId.Compute(new byte[] { 1, 2, 3 }), (string)parsed["content"][0]["hash"]);
        }

        [TestMethod]
        public async Task SaveAvatar_SignsAndPostsAProfileEntityToTheContentServer()
        {
            var recorder = new Recorder();
            var provider = new DecentralandOASIS("http://localhost:6969", recorder);
            provider.ConfigureDeployment(ThrowawayKey);
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "atlas-test" };
            avatar.MetaData["SnapshotsBase64"] = "{\"face256\":\"AQID\",\"body\":\"BAUG\"}";
            var saved = await provider.SaveAvatarAsync(avatar);
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.IsTrue(saved.IsSaved);
            Assert.AreEqual(1, recorder.Requests.Count);
            StringAssert.EndsWith(recorder.Requests[0].Url, "/content/entities");
            var body = recorder.Requests[0].Body;
            StringAssert.Contains(body, "authChain[1][type]");
            StringAssert.Contains(body, "ECDSA_SIGNED_ENTITY");
            StringAssert.Contains(body, ThrowawayAddress);
            StringAssert.Contains(body, avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.DecentralandOASIS]);
        }

        [TestMethod]
        public async Task SaveAvatar_WithoutSnapshots_ErrorsAndSendsNothing()
        {
            var recorder = new Recorder();
            var provider = new DecentralandOASIS("http://localhost:6969", recorder);
            provider.ConfigureDeployment(ThrowawayKey);
            var saved = await provider.SaveAvatarAsync(new Avatar { Id = Guid.NewGuid(), Username = "x" });
            Assert.IsTrue(saved.IsError);
            StringAssert.Contains(saved.Message, "SnapshotsBase64");
            Assert.AreEqual(0, recorder.Requests.Count);
        }

        [TestMethod]
        public async Task SaveAvatar_WithoutADeploymentKey_ErrorsAndSendsNothing()
        {
            var recorder = new Recorder();
            var saved = await new DecentralandOASIS("http://localhost:6969", recorder).SaveAvatarAsync(new Avatar { Id = Guid.NewGuid(), Username = "x" });
            Assert.IsTrue(saved.IsError);
            StringAssert.Contains(saved.Message, "ConfigureDeployment");
            Assert.AreEqual(0, recorder.Requests.Count);
        }

        [TestMethod]
        public async Task SaveHolon_DeploysASceneAndKeepsTheEntityId_ButNeedsPointersAndMetadata()
        {
            var recorder = new Recorder();
            var provider = new DecentralandOASIS("http://localhost:6969", recorder);
            provider.ConfigureDeployment(ThrowawayKey);
            var missing = await provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid() });
            Assert.IsTrue(missing.IsError);
            Assert.AreEqual(0, recorder.Requests.Count);

            var scene = new Holon { Id = Guid.NewGuid() };
            scene.MetaData["Pointers"] = "0,0;0,1";
            scene.MetaData["SceneMetadata"] = "{\"main\":\"bin/game.js\"}";
            scene.MetaData["ContentFilesBase64"] = "{\"bin/game.js\":\"AQID\"}";
            var saved = await provider.SaveHolonAsync(scene);
            Assert.IsFalse(saved.IsError, saved.Message);
            StringAssert.Contains(recorder.Requests[0].Body, "bin/game.js");
            Assert.IsFalse(string.IsNullOrEmpty(scene.ProviderUniqueStorageKey[Core.Enums.ProviderType.DecentralandOASIS]));
        }

        [TestMethod]
        public async Task SaveHolons_ReportsEachRejectedScene_AndASuccessfulBatchSavesAll()
        {
            var recorder = new Recorder { Status = HttpStatusCode.BadRequest };
            var provider = new DecentralandOASIS("http://localhost:6969", recorder);
            provider.ConfigureDeployment(ThrowawayKey);
            Holon Scene() { var h = new Holon { Id = Guid.NewGuid() }; h.MetaData["Pointers"] = "1,1"; h.MetaData["SceneMetadata"] = "{}"; return h; }
            var rejected = await provider.SaveHolonsAsync(new IHolonList(Scene(), Scene()));
            Assert.IsTrue(rejected.IsError);
            StringAssert.Contains(rejected.Message, "400");
            recorder.Status = HttpStatusCode.OK;
            var ok = await provider.SaveHolonsAsync(new IHolonList(Scene(), Scene()));
            Assert.IsFalse(ok.IsError, ok.Message);
            Assert.AreEqual(2, new List<Core.Interfaces.IHolon>(ok.Result).Count);
        }

        private sealed class IHolonList : List<Core.Interfaces.IHolon> { public IHolonList(params Core.Interfaces.IHolon[] items) : base(items) { } }
    }
}
