using System.Net;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web7.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.Web7.WebAPI.IntegrationTests
{
    /// <summary>
    /// The WEB7 host over REST, GraphQL and gRPC: anonymous callers are refused on every transport, the acting avatar is the
    /// signed-in caller whatever avatar id a header, argument or request field names, and sessions and spaces are only
    /// visible to their owners and members.
    /// </summary>
    [TestClass]
    public sealed class Web7CallerTests
    {
        private const string Symbiosis = "oasis.web7.SymbiosisService";
        private const string Collective = "oasis.web7.CollectiveConsciousnessService";

        private static async Task<Guid> StartSessionAsync(Guid caller)
        {
            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions?consentGranted=true&avatarId={caller}", caller, avatarIdHeader: caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            return Guid.Parse(body["result"]["id"].GetValue<string>());
        }

        private static async Task<Guid> CreateSpaceAsync(Guid caller)
        {
            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/collective-consciousness/spaces?name=Room&avatarId={caller}", caller, avatarIdHeader: caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            return Guid.Parse(body["result"]["id"].GetValue<string>());
        }

        private static object[] Samples(int count) => Enumerable.Range(0, count)
            .Select(_ => (object)new { signalType = "HRV", channel = "chest", sampleRateHz = 4.0, values = new[] { 800.0, 810, 790, 805, 795, 812, 798, 801 } })
            .ToArray();

        [TestMethod]
        public async Task Health_IsPublic()
        {
            var (status, _) = await TestHost.SendAsync(HttpMethod.Get, "/health");
            Assert.AreEqual(HttpStatusCode.OK, status);
        }

        [TestMethod]
        public async Task Rest_RefusesAnonymousCallersThatNameAnAvatar()
        {
            Guid named = Guid.NewGuid();
            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions?consentGranted=true&avatarId={named}", avatarIdHeader: named);
            Assert.AreEqual(HttpStatusCode.Unauthorized, status);
        }

        [TestMethod]
        public async Task GraphQL_RefusesAnonymousCallers()
        {
            var (status, body) = await TestHost.GraphQLAsync($"mutation {{ startSymbiosisSession(avatarId: \"{Guid.NewGuid()}\", consentGranted: true) {{ id }} }}");
            Assert.AreEqual(HttpStatusCode.Unauthorized, status, body?.ToJsonString());
            Assert.IsNull(body?["data"]);
        }

        [TestMethod]
        public async Task Grpc_RefusesAnonymousCallers()
        {
            byte[] request = TestHost.WithAvatarIdField(Guid.NewGuid(), new StartSessionRequest { ConsentGranted = true, Retention = "Ephemeral" });
            RpcException refused = await Assert.ThrowsExceptionAsync<RpcException>(() =>
                TestHost.CallGrpcAsync(Symbiosis, "StartSession", request, StartSessionResponse.Parser));
            Assert.AreEqual(StatusCode.Unauthenticated, refused.StatusCode);
        }

        [TestMethod]
        public async Task Rest_SessionBelongsToTheSignedInCallerNotTheNamedAvatar()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();

            var (refused, _) = await TestHost.SendAsync(HttpMethod.Post, "/v1/symbiosis/sessions?consentGranted=true", caller, avatarIdHeader: named);
            Assert.AreEqual(HttpStatusCode.Forbidden, refused);
            var (refusedByQuery, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions?consentGranted=true&avatarId={named}", caller);
            Assert.AreEqual(HttpStatusCode.Forbidden, refusedByQuery);

            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions?consentGranted=true&avatarId={caller}", caller, avatarIdHeader: caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            Assert.AreEqual(caller.ToString(), body["result"]["avatarId"].GetValue<string>());
            string sessionId = body["result"]["id"].GetValue<string>();

            var (otherStatus, _) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{sessionId}?avatarId={named}", named, avatarIdHeader: named);
            Assert.AreEqual(HttpStatusCode.NotFound, otherStatus);

            var (ownStatus, own) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{sessionId}", caller);
            Assert.AreEqual(HttpStatusCode.OK, ownStatus);
            Assert.AreEqual(sessionId, own["result"]["id"].GetValue<string>());
        }

        [TestMethod]
        public async Task GraphQL_SessionBelongsToTheSignedInCaller()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();

            var (_, refused) = await TestHost.GraphQLAsync($"mutation {{ startSymbiosisSession(avatarId: \"{named}\", consentGranted: true) {{ id }} }}", caller);
            Assert.IsNotNull(refused["errors"], refused.ToJsonString());

            var (status, body) = await TestHost.GraphQLAsync($"mutation {{ startSymbiosisSession(avatarId: \"{caller}\", consentGranted: true) {{ id avatarId }} }}", caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            JsonNode session = body["data"]["startSymbiosisSession"];
            Assert.AreEqual(caller.ToString(), session["avatarId"].GetValue<string>());

            var (_, other) = await TestHost.GraphQLAsync($"query {{ symbiosisSession(sessionId: \"{session["id"]}\") {{ id }} }}", named);
            Assert.IsNotNull(other["errors"], other.ToJsonString());
            Assert.IsNull(other["data"]?["symbiosisSession"]);
        }

        [TestMethod]
        public async Task Grpc_SessionBelongsToTheSignedInCallerNotTheAvatarIdField()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();

            StartSessionResponse started = await TestHost.CallGrpcAsync(Symbiosis, "StartSession",
                TestHost.WithAvatarIdField(named, new StartSessionRequest { ConsentGranted = true, Retention = "Ephemeral" }), StartSessionResponse.Parser, caller);
            Assert.IsFalse(started.IsError, started.Message);
            Assert.AreEqual(caller.ToString(), started.Session.AvatarId);

            GetSessionResponse other = await TestHost.CallGrpcAsync(Symbiosis, "GetSession",
                TestHost.WithAvatarIdField(caller, new GetSessionRequest { SessionId = started.Session.Id }), GetSessionResponse.Parser, named);
            Assert.IsTrue(other.IsError);
            Assert.IsNull(other.Session);

            GetSessionResponse own = await TestHost.CallGrpcAsync(Symbiosis, "GetSession",
                TestHost.WithAvatarIdField(named, new GetSessionRequest { SessionId = started.Session.Id }), GetSessionResponse.Parser, caller);
            Assert.IsFalse(own.IsError, own.Message);
        }

        [TestMethod]
        public async Task Grpc_InvalidIdGetsAFixedMessage()
        {
            GetSessionResponse reply = await TestHost.CallGrpcAsync(Symbiosis, "GetSession",
                new GetSessionRequest { SessionId = "not-an-id" }.ToByteArray(), GetSessionResponse.Parser, Guid.NewGuid());
            Assert.IsTrue(reply.IsError);
            Assert.AreEqual("The request is not valid.", reply.Message);
        }

        [TestMethod]
        public async Task Rest_AnotherCallerCannotEndASession()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid sessionId = await StartSessionAsync(owner);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{sessionId}/end?avatarId={other}", other, avatarIdHeader: other);
            Assert.AreEqual(HttpStatusCode.NotFound, status);

            var (_, body) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{sessionId}", owner);
            Assert.IsTrue(body["result"]["isActive"].GetValue<bool>());
        }

        [TestMethod]
        public async Task Rest_AnotherCallerCannotSubmitSignals()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid sessionId = await StartSessionAsync(owner);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{sessionId}/signals", other, Samples(1), avatarIdHeader: other);
            Assert.AreEqual(HttpStatusCode.NotFound, status);
        }

        [TestMethod]
        public async Task Rest_OversizedSignalBatchIsRefused()
        {
            Guid owner = Guid.NewGuid();
            Guid sessionId = await StartSessionAsync(owner);

            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{sessionId}/signals", owner, Samples(33));
            Assert.AreEqual(HttpStatusCode.BadRequest, status, body?.ToJsonString());

            var (accepted, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{sessionId}/signals", owner, Samples(32));
            Assert.AreEqual(HttpStatusCode.OK, accepted);
        }

        [TestMethod]
        public async Task Rest_AuditLogKeepsTheNewestEntries()
        {
            Guid owner = Guid.NewGuid();
            Guid sessionId = await StartSessionAsync(owner);

            for (int i = 0; i < 105; i++)
            {
                var (status, body) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/symbiosis/sessions/{sessionId}/signals", owner, Samples(1));
                Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            }

            var (_, session) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/symbiosis/sessions/{sessionId}", owner);
            JsonArray audit = session["result"]["auditLog"].AsArray();
            Assert.AreEqual(100, audit.Count);
            Assert.AreEqual(6, session["result"]["auditEntriesDropped"].GetValue<long>());
        }

        [TestMethod]
        public async Task Rest_OnlyCreatorAndMembersSeeASpace()
        {
            Guid creator = Guid.NewGuid(), member = Guid.NewGuid(), outsider = Guid.NewGuid();
            Guid spaceId = await CreateSpaceAsync(creator);

            var (outsiderStatus, _) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/collective-consciousness/spaces/{spaceId}/field", outsider, avatarIdHeader: outsider);
            Assert.AreEqual(HttpStatusCode.NotFound, outsiderStatus);

            Guid memberSession = await StartSessionAsync(member);
            var (joinStatus, join) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/collective-consciousness/spaces/{spaceId}/join/{memberSession}", member);
            Assert.AreEqual(HttpStatusCode.OK, joinStatus, join?.ToJsonString());

            var (memberStatus, memberView) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/collective-consciousness/spaces/{spaceId}/field", member);
            Assert.AreEqual(HttpStatusCode.OK, memberStatus, memberView?.ToJsonString());
            Assert.AreEqual(0, memberView["result"]["participantSessionIds"].AsArray().Count);
            Assert.AreEqual(1, memberView["result"]["participantCount"].GetValue<int>());

            var (_, creatorView) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/collective-consciousness/spaces/{spaceId}/field", creator);
            CollectionAssert.AreEqual(new[] { memberSession.ToString() },
                creatorView["result"]["participantSessionIds"].AsArray().Select(id => id.GetValue<string>()).ToArray());
        }

        [TestMethod]
        public async Task Rest_JoiningWithAnotherCallersSessionIsRefused()
        {
            Guid creator = Guid.NewGuid(), owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid spaceId = await CreateSpaceAsync(creator);
            Guid ownerSession = await StartSessionAsync(owner);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/collective-consciousness/spaces/{spaceId}/join/{ownerSession}", other, avatarIdHeader: other);
            Assert.AreNotEqual(HttpStatusCode.OK, status);

            var (_, creatorView) = await TestHost.SendAsync(HttpMethod.Get, $"/v1/collective-consciousness/spaces/{spaceId}/field", creator);
            Assert.AreEqual(0, creatorView["result"]["participantSessionIds"].AsArray().Count);
        }

        [TestMethod]
        public async Task Grpc_SpaceBelongsToTheSignedInCaller()
        {
            Guid creator = Guid.NewGuid(), named = Guid.NewGuid();

            CreateSpaceResponse created = await TestHost.CallGrpcAsync(Collective, "CreateSpace",
                TestHost.WithAvatarIdField(named, new CreateSpaceRequest { Name = "Room" }), CreateSpaceResponse.Parser, creator);
            Assert.IsFalse(created.IsError, created.Message);

            GetAggregateFieldResponse namedView = await TestHost.CallGrpcAsync(Collective, "GetAggregateField",
                TestHost.WithAvatarIdField(creator, new GetAggregateFieldRequest { SpaceId = created.Space.Id }), GetAggregateFieldResponse.Parser, named);
            Assert.IsTrue(namedView.IsError);

            GetAggregateFieldResponse own = await TestHost.CallGrpcAsync(Collective, "GetAggregateField",
                new GetAggregateFieldRequest { SpaceId = created.Space.Id }.ToByteArray(), GetAggregateFieldResponse.Parser, creator);
            Assert.IsFalse(own.IsError, own.Message);
        }
    }

}
