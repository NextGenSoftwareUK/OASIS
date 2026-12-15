using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>The bootstrap authority as holons on a real MongoDB replica set (CI: SUBSCRIPTION_TEST_MONGODB_URI).</summary>
public sealed class BootstrapAuthorityNativeTests
{
    private static readonly DateTime Now = new(2026, 10, 18, 2, 0, 0, DateTimeKind.Utc);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Value = new(Now, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Value;
    }
    private sealed record Harness(OurWorldNativeFixture Fixture, LedgerStore Ledger, HolonBootstrapAuthority Authority, Clock Clock, Guid Id) : IAsyncDisposable
    {
        public BootstrapAuthorityRecord Record(long revision = 1) => new()
        { Id = Id.ToString("D"), Revision = revision, Ready = true, Enabled = true, Role = AvatarType.User, TokenVersion = 2,
            KarmaVersion = 3, Karma = 123, VerifiedUntilUtc = Now.AddMinutes(1) };
        public Task<BootstrapAuthorityRecord> Stored() => Ledger.RunAsync((s, ct) => s.GetAsync(HolonBootstrapAuthority.Records, Id.ToString("D"), ct), default);
        public ValueTask DisposeAsync() => Fixture.DisposeAsync();
    }
    private static async Task<Harness> Create(bool provision = true)
    {
        var fixture = await OurWorldNativeFixture.Create("bootstrap");
        var ledger = new LedgerStore(fixture.Store);
        var clock = new Clock();
        var harness = new Harness(fixture, ledger, new HolonBootstrapAuthority(ledger, clock), clock, Guid.NewGuid());
        if (provision) await harness.Authority.ProvisionVerifiedAsync(harness.Record());
        return harness;
    }

    [OurWorldNativeFact] public async Task ConcurrentInvalidationHasExactlyOneWinner()
    {
        await using var h = await Create();
        var attempts = Enumerable.Range(0, 16).Select(async _ =>
        { try { return await h.Authority.InvalidateAsync(h.Id, 1); } catch (InvalidOperationException) { return 0L; } });
        var results = await Task.WhenAll(attempts);
        Assert.Single(results, x => x == 2); Assert.Equal(15, results.Count(x => x == 0));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
        var stored = await h.Stored();
        Assert.Equal(2, stored.Revision); Assert.False(stored.Ready);
    }

    [OurWorldNativeFact] public async Task PublishRestoresOnlyExactInvalidatedRevisionAndRejectsReplay()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(h.Record()));
        var next = h.Record(2); next.KarmaVersion = 4; next.Karma = 456;
        await h.Authority.PublishAsync(next);
        Assert.Equal(456, (await h.Authority.ReadAsync(h.Id, 2)).Karma);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(next));
    }

    [OurWorldNativeFact] public async Task PublicationCannotRollBackVersions()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        var security = h.Record(2); security.TokenVersion = 1;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(security));
        var karma = h.Record(2); karma.KarmaVersion = 2;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(karma));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
    }

    [OurWorldNativeFact] public async Task NewAuthorityOverTheSameStoreCannotForgetAnUnfinishedMutation()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        var restarted = new HolonBootstrapAuthority(new LedgerStore(h.Fixture.Store), h.Clock);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.ReadAsync(h.Id, 2));
        var next = h.Record(2); next.TokenVersion = 3; next.Enabled = false;
        await restarted.PublishAsync(next);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Authority.ReadAsync(h.Id, 2));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Authority.ReadAsync(h.Id, 3));
    }

    [OurWorldNativeFact] public async Task ChangedValuesRequireNewVersions()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        var security = h.Record(2); security.Enabled = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(security));
        var karma = h.Record(2); karma.Karma = 999;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(karma));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
    }

    [OurWorldNativeFact] public async Task ExpiryIsRejectedAtResponseTime()
    {
        await using var h = await Create();
        h.Clock.Value = new DateTimeOffset(Now.AddMinutes(1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
    }

    [OurWorldNativeFact] public async Task RoleChangeRequiresNewTokenVersionAndRevokesOldTokens()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        var next = h.Record(2); next.Role = AvatarType.Wizard;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.PublishAsync(next));
        next.TokenVersion = 3;
        await h.Authority.PublishAsync(next);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => h.Authority.ReadAsync(h.Id, 2));
        Assert.Equal(AvatarType.Wizard, (await h.Authority.ReadAsync(h.Id, 3)).Role);
    }

    [OurWorldNativeFact] public async Task MissingOrUnknownPersistedRoleCannotAuthenticate()
    {
        foreach (int? role in new int?[] { null, 999 })
        {
            await using var h = await Create();
            await h.Ledger.RunAsync(async (s, ct) =>
            {
                var stored = await s.GetAsync(HolonBootstrapAuthority.Records, h.Id.ToString("D"), ct);
                stored.Role = role.HasValue ? (AvatarType?)role.Value : null;
                s.Replace(HolonBootstrapAuthority.Records, stored);
                return true;
            }, default);
            await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
        }
    }

    [OurWorldNativeFact] public async Task TrustedProvisioningInsertsOnlyOnceWithoutReplacingExistingAuthority()
    {
        await using var h = await Create();
        Assert.Equal(123, (await h.Authority.ReadAsync(h.Id, 2)).Karma);
        var overwrite = h.Record(); overwrite.Karma = 999; overwrite.Role = AvatarType.Wizard;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ProvisionVerifiedAsync(overwrite));
        var unchanged = await h.Authority.ReadAsync(h.Id, 2);
        Assert.Equal(123, unchanged.Karma); Assert.Equal(AvatarType.User, unchanged.Role);
    }

    [OurWorldNativeFact] public async Task ProvisioningCannotReenableAnUnfinishedMutation()
    {
        await using var h = await Create();
        await h.Authority.InvalidateAsync(h.Id, 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ProvisionVerifiedAsync(h.Record()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
        Assert.Equal(2, (await h.Stored()).Revision);
    }

    [OurWorldNativeFact] public async Task ProvisioningRequiresInitialRevision()
    {
        await using var h = await Create(provision: false);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => h.Authority.ProvisionVerifiedAsync(h.Record(0)));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => h.Authority.ProvisionVerifiedAsync(h.Record(2)));
        Assert.Null(await h.Stored());
    }

    [OurWorldNativeFact] public async Task LogicalMutationRunsOnceOnlyAfterDurableInvalidation()
    {
        await using var h = await Create();
        var calls = 0;
        var result = await h.Authority.MutateVerifiedAsync(h.Id, 1, async (revision, token) =>
        {
            calls++;
            await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2, token));
            var persisted = await h.Stored();
            Assert.False(persisted.Ready); Assert.Equal(revision, persisted.Revision);
            var next = h.Record(revision); next.KarmaVersion = 4; next.Karma = 456;
            return ("canonical-success", next);
        });
        Assert.Equal("canonical-success", result); Assert.Equal(1, calls);
        Assert.Equal(456, (await h.Authority.ReadAsync(h.Id, 2)).Karma);
    }

    [OurWorldNativeFact] public async Task InvalidationConflictNeverStartsCanonicalMutation()
    {
        await using var h = await Create();
        var calls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.MutateVerifiedAsync(h.Id, 2, (revision, token) =>
        { calls++; return Task.FromResult((true, h.Record(revision))); }));
        Assert.Equal(0, calls); Assert.Equal(123, (await h.Authority.ReadAsync(h.Id, 2)).Karma);
    }

    [OurWorldNativeFact] public async Task CanonicalFailureNeverRetriesOrRestoresOldAuthority()
    {
        await using var h = await Create();
        var calls = 0; var failure = new InvalidOperationException("controlled uncertain canonical outcome");
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.MutateVerifiedAsync<bool>(h.Id, 1, (revision, token) =>
        { calls++; throw failure; }));
        Assert.Same(failure, thrown); Assert.Equal(1, calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
    }

    [OurWorldNativeFact] public async Task WrongVerifiedMutationIdentityCannotPublish()
    {
        await using var h = await Create();
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.MutateVerifiedAsync(h.Id, 1, (revision, token) =>
        { var next = h.Record(revision); next.Id = Guid.NewGuid().ToString("D"); return Task.FromResult((true, next)); }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
        await using var other = await Create();
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.Authority.MutateVerifiedAsync(other.Id, 1, (revision, token) =>
        { var next = other.Record(revision); next.Revision++; return Task.FromResult((true, next)); }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => other.Authority.ReadAsync(other.Id, 2));
    }

    [OurWorldNativeFact] public async Task CancellationAfterCanonicalMutationKeepsAuthorityUnavailable()
    {
        await using var h = await Create();
        using var cancellation = new CancellationTokenSource(); var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Authority.MutateVerifiedAsync(h.Id, 1, (revision, token) =>
        { calls++; cancellation.Cancel(); return Task.FromResult((true, h.Record(revision))); }, cancellation.Token));
        Assert.Equal(1, calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Authority.ReadAsync(h.Id, 2));
    }
}
