using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The app that scopes the second sign-in step is the one the server verified (id and key), never the bare
/// X-OASIS-App-Id header, so a client cannot leave the second step by omitting or changing that header.
/// </summary>
public sealed class MfaAppScopeTests
{
    private const string Key = "oak_test-key";

    /// <summary>App accounts as the real repository decides them: the id and the key must both match an active account.</summary>
    private sealed class Accounts : IAppAccountRepository
    {
        public int Lookups;
        public Task<AppAccountRecord> VerifyAppCredentialAsync(string appId, string apiKey, CancellationToken cancellationToken = default)
        {
            Lookups++;
            return Task.FromResult(appId == "piper" && AppAccountRules.KeyMatches(apiKey, AppAccountRules.Hash(Key)) ? new AppAccountRecord { AppId = "piper", Status = "active" } : null!);
        }
        public Task<(AppAccountRecord Account, string ApiKey)> CreateAppAccountAsync(string appId, string name, string planId, string actor, string reason, bool pooledQuota = false, string perUserPlanId = null!, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<(AppAccountRecord Account, string ApiKey)> RotateAppAccountKeyAsync(string appId, string actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<AppAccountRecord> UpdateAppAccountAsync(string appId, string planId, string status, string actor, string reason, bool? pooledQuota = null, string perUserPlanId = null!, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<AppAccountRecord>> ListAppAccountsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static IHeaderDictionary Headers(string? id, string? key)
    {
        var headers = new HeaderDictionary();
        if (id != null) headers["X-OASIS-App-Id"] = id;
        if (key != null) headers["X-OASIS-App-Key"] = key;
        return headers;
    }

    private static MfaSettings Mfa(params string[] apps) => new() { Enabled = true, Apps = apps.ToList() };

    [Fact]
    public async Task An_app_with_the_right_id_and_key_is_identified()
        => Assert.Equal("piper", await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), new Accounts(), Mfa("piper"), default));

    [Theory]
    [InlineData("piper", null)]            // id only: a claim
    [InlineData("piper", "wrong-key")]
    [InlineData("other", Key)]             // a key that belongs to no such app
    [InlineData(null, Key)]
    [InlineData(null, null)]
    [InlineData("", "")]
    public async Task A_header_claim_without_a_matching_key_is_no_app_at_all(string? id, string? key)
        => Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers(id, key), new Accounts(), Mfa("piper"), default));

    [Fact]
    public async Task Nothing_is_looked_up_when_the_second_step_is_not_limited_to_listed_apps()
    {
        var accounts = new Accounts();

        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), accounts, Mfa(), default));
        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), accounts, new MfaSettings { Enabled = false, Apps = new() { "piper" } }, default));
        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), null, Mfa("piper"), default));
        Assert.Equal(0, accounts.Lookups);
    }
}
