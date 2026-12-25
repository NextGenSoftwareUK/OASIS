using System;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

public sealed class LedgerKindTests
{
    private sealed class Item { public string Id { get; set; } }

    [Fact]
    public void IdentityIsStablePerKindAndKey()
    {
        var first = new LedgerKind<Item>("items", x => x.Id);
        var same = new LedgerKind<Item>("items", x => x.Id);
        var other = new LedgerKind<Item>("others", x => x.Id);
        first.IdOf("a").Should().Be(same.IdOf("a"));
        first.IdOf("a").Should().NotBe(first.IdOf("b"));
        first.IdOf("a").Should().NotBe(other.IdOf("a"));
    }

    [Fact]
    public void ARecordWithoutAKeyIsRefused()
    {
        var kind = new LedgerKind<Item>("items", x => x.Id);
        kind.Invoking(k => k.KeyOf(new Item())).Should().Throw<ArgumentException>();
        kind.Invoking(k => k.IdOf("")).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("subscription_usage_buckets", true)]
    [InlineData("subscription_usage_grant_buckets", true)]
    [InlineData("subscription_usage_events", false)]
    [InlineData("subscription_usage_audit", false)]
    public void OnlyCountersDropOldVersions(string name, bool currentOnly) =>
        new LedgerKind<Item>(name, x => x.Id).KeepsOnlyCurrentVersion.Should().Be(currentOnly);

    [Fact]
    public void DocumentsKeepTypesExactly()
    {
        var at = new DateTime(2026, 12, 24, 10, 30, 0, DateTimeKind.Utc);
        var document = LedgerDocument.Create("1", "setting", ("amount", 0.1234567890123m), ("count", 5L), ("on", true), ("at", at), ("none", null));
        document.Money("amount").Should().Be(0.1234567890123m);
        document.Long("count").Should().Be(5);
        document.Bool("on").Should().BeTrue();
        document.Time("at").Should().Be(at);
        document.Has("none").Should().BeFalse();
        document.Text("missing").Should().BeNull();
    }

    [Fact]
    public void ProjectedFieldsShareOnePrefix()
    {
        LedgerFields.Key("UserId").Should().Be(LedgerKeys.UserId);
        LedgerFields.Ticks(new DateTime(1, 1, 1, 0, 0, 1, DateTimeKind.Utc)).Should().Be(TimeSpan.TicksPerSecond);
    }
}
