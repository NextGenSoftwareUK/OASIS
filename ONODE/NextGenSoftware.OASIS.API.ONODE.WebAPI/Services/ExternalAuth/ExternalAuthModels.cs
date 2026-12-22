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
        public DateTime ExpiresUtc { get; set; }
    }

    /// <summary>The result of a finished flow, held for one redemption by the browser that started it.</summary>
    public sealed class ExternalAuthTicket
    {
        public string Id { get; set; }
        public ExternalOutcome Outcome { get; set; }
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

        public ExternalAuthFlow StartFlow(string provider, string returnUrl, Guid linkAvatarId, string codeVerifier)
        {
            Sweep();
            var f = new ExternalAuthFlow { State = RandomToken(), Provider = provider, Nonce = RandomToken(), CodeVerifier = codeVerifier, ReturnUrl = returnUrl, LinkAvatarId = linkAvatarId, ExpiresUtc = _now().Add(FlowLifetime) };
            _flows[f.State] = f; return f;
        }
        public ExternalAuthFlow TakeFlow(string state)
            => !string.IsNullOrEmpty(state) && _flows.TryRemove(state, out var f) && f.ExpiresUtc > _now() ? f : null;

        public ExternalAuthTicket IssueTicket(ExternalOutcome outcome)
        {
            var t = new ExternalAuthTicket { Id = RandomToken(), Outcome = outcome, ExpiresUtc = _now().Add(TicketLifetime) };
            _tickets[t.Id] = t; return t;
        }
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
