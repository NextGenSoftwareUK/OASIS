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

    [Fact]
    public async Task An_app_with_the_right_id_and_key_is_identified()
        => Assert.Equal("piper", await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), new Accounts(), default));

    [Theory]
    [InlineData("piper", null)]            // id only: a claim
    [InlineData("piper", "wrong-key")]
    [InlineData("other", Key)]             // a key that belongs to no such app
    [InlineData(null, Key)]
    [InlineData(null, null)]
    [InlineData("", "")]
    public async Task A_header_claim_without_a_matching_key_is_no_app_at_all(string? id, string? key)
        => Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers(id, key), new Accounts(), default));

    [Fact]
    public async Task A_request_reads_the_app_account_once_however_many_callers_ask()
    {
        var accounts = new Accounts();
        var context = new DefaultHttpContext();
        context.Request.Headers["X-OASIS-App-Id"] = "piper";
        context.Request.Headers["X-OASIS-App-Key"] = Key;

        var first = await VerifiedAppIdentity.VerifyOncePerRequestAsync(context, accounts, default);
        var second = await VerifiedAppIdentity.VerifyOncePerRequestAsync(context, accounts, default);
        Assert.Equal("piper", await VerifiedAppIdentity.ResolveAsync(context, accounts, default));

        Assert.Same(first, second);
        Assert.Equal(1, accounts.Lookups);

        context.Request.Headers["X-OASIS-App-Key"] = "wrong-key"; // a changed credential is never answered from the cache
        Assert.Null(await VerifiedAppIdentity.VerifyOncePerRequestAsync(context, accounts, default));
        Assert.Equal(2, accounts.Lookups);
    }

    [Fact]
    public async Task Nothing_is_looked_up_without_both_the_app_id_and_the_key()
    {
        var accounts = new Accounts();

        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers("piper", null), accounts, default));
        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers(null, Key), accounts, default));
        Assert.Null(await VerifiedAppIdentity.ResolveAsync(Headers("piper", Key), null, default));
        Assert.Equal(0, accounts.Lookups);
    }
}
