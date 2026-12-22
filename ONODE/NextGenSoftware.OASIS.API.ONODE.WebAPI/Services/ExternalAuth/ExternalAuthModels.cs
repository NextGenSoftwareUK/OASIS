using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    /// <summary>What a provider proved about the person: a stable subject and, when the provider vouches for it, a verified email.</summary>
    public sealed class ExternalIdentity
    {
        public string Provider { get; set; }
        public string Subject { get; set; }
        public string Email { get; set; }
        public bool EmailVerified { get; set; }
        public string Name { get; set; }
        public string Picture { get; set; }
    }

    public static class ExternalStatus
    {
        public const string SignedIn = "signed_in", SignedUp = "signed_up", Linked = "linked", LinkRequired = "link_required", Error = "error";
    }

    public sealed class ExternalOutcome
    {
        public string Status { get; set; }
        public IAvatar Avatar { get; set; }
        public ExternalIdentity Identity { get; set; }
        public string Message { get; set; }
        public string ErrorCode { get; set; }
        public static ExternalOutcome Fail(string code, string message) => new ExternalOutcome { Status = ExternalStatus.Error, ErrorCode = code, Message = message };
    }

    /// <summary>State of a started flow. Single use, short life; it never leaves the server.</summary>
    public sealed class ExternalAuthFlow
    {
        public string State { get; set; }
        public string Provider { get; set; }
        public string Nonce { get; set; }
        public string CodeVerifier { get; set; }
        public string ReturnUrl { get; set; }
        public Guid LinkAvatarId { get; set; }            // set when an authenticated avatar started a "link" flow
        /// <summary>SHA-256 (hex) of a secret the starting page keeps (PKCE-style). The result can be redeemed only by whoever holds it.</summary>
        public string ChallengeHash { get; set; }
        public string ClientIp { get; set; }
        public DateTime ExpiresUtc { get; set; }
    }

    /// <summary>The result of a finished flow, held for one redemption by the browser that started it.</summary>
    public sealed class ExternalAuthTicket
    {
        public string Id { get; set; }
        /// <summary>What the provider proved. Nothing is done with it (no sign-in, no link) until the ticket is redeemed by the page that started the flow.</summary>
        public ExternalIdentity Identity { get; set; }
        public ExternalOutcome Failure { get; set; }
        public Guid LinkAvatarId { get; set; }
        public string ChallengeHash { get; set; }
        public DateTime ExpiresUtc { get; set; }
    }

    /// <summary>Short-lived single-use stores (flow state and result tickets). Ephemeral by design, like the DID challenge store.</summary>
    public sealed class ExternalAuthStore
    {
        public static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(2);
        private readonly ConcurrentDictionary<string, ExternalAuthFlow> _flows = new();
        private readonly ConcurrentDictionary<string, ExternalAuthTicket> _tickets = new();
        private readonly Func<DateTime> _now;
        public ExternalAuthStore(Func<DateTime> utcNow = null) { _now = utcNow ?? (() => DateTime.UtcNow); }

        public static string RandomToken(int bytes = 32) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();

        public const int MaxOpenFlows = 10000;
        public const int MaxOpenFlowsPerClient = 20;
        public ExternalAuthFlow StartFlow(string provider, string returnUrl, Guid linkAvatarId, string codeVerifier, string challengeHash = null, string clientIp = null)
        {
            Sweep();
            if (_flows.Count >= MaxOpenFlows) return null;   // refuse new flows rather than grow without bound
            // One client cannot use up everyone's slots: the cap that matters is per address.
            if (clientIp != null && _flows.Values.Count(x => x.ClientIp == clientIp) >= MaxOpenFlowsPerClient) return null;
            var f = new ExternalAuthFlow { ChallengeHash = challengeHash, ClientIp = clientIp, State = RandomToken(), Provider = provider, Nonce = RandomToken(), CodeVerifier = codeVerifier, ReturnUrl = returnUrl, LinkAvatarId = linkAvatarId, ExpiresUtc = _now().Add(FlowLifetime) };
            _flows[f.State] = f; return f;
        }
        public ExternalAuthFlow TakeFlow(string state)
            => !string.IsNullOrEmpty(state) && _flows.TryRemove(state, out var f) && f.ExpiresUtc > _now() ? f : null;

        public ExternalAuthTicket IssueTicket(ExternalIdentity identity, ExternalAuthFlow flow)
            => Issue(new ExternalAuthTicket { Identity = identity, LinkAvatarId = flow.LinkAvatarId, ChallengeHash = flow.ChallengeHash });
        public ExternalAuthTicket IssueFailure(ExternalOutcome failure, ExternalAuthFlow flow)
            => Issue(new ExternalAuthTicket { Failure = failure, LinkAvatarId = flow.LinkAvatarId, ChallengeHash = flow.ChallengeHash });

        /// <summary>True when the browser-held value hashes to the stored one (constant time).</summary>
        public static bool HashMatches(string expectedHash, string value)
            => !string.IsNullOrEmpty(expectedHash) && !string.IsNullOrEmpty(value) && value.Length <= 256
               && CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(expectedHash), System.Text.Encoding.ASCII.GetBytes(Sha256Hex(value)));
        public static string Sha256Hex(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value ?? ""))).ToLowerInvariant();

        private ExternalAuthTicket Issue(ExternalAuthTicket t)
        {
            t.Id = RandomToken(); t.ExpiresUtc = _now().Add(TicketLifetime);
            _tickets[t.Id] = t; return t;
        }
        /// <summary>Reads a ticket without using it up (for checks that must not burn it, such as asking for a second factor).</summary>
        public ExternalAuthTicket PeekTicket(string id)
            => !string.IsNullOrEmpty(id) && _tickets.TryGetValue(id, out var t) && t.ExpiresUtc > _now() ? t : null;
        public ExternalAuthTicket TakeTicket(string id)
            => !string.IsNullOrEmpty(id) && _tickets.TryRemove(id, out var t) && t.ExpiresUtc > _now() ? t : null;

        private void Sweep()
        {
            var now = _now();
            foreach (var k in _flows.Where(p => p.Value.ExpiresUtc <= now).Select(p => p.Key).ToList()) _flows.TryRemove(k, out _);
            foreach (var k in _tickets.Where(p => p.Value.ExpiresUtc <= now).Select(p => p.Key).ToList()) _tickets.TryRemove(k, out _);
        }
    }
}
