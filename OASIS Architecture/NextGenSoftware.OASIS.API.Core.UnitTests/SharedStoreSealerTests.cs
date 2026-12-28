using System.Security.Cryptography;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Security;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class SharedStoreSealerTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void OpensWhatItSealedAndShowsNoneOfIt()
    {
        var sealer = new SharedStoreSealer("StoreA", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var value = sealer.Seal("Avatar", Id, "record", "someone@example.test");

        SharedStoreSealer.IsSealed(value).Should().BeTrue();
        value.Should().NotContain("someone");
        sealer.Seal("Avatar", Id, "record", "someone@example.test").Should().NotBe(value);
        sealer.Open("Avatar", Id, "record", value).Should().Be("someone@example.test");
    }

    [Fact]
    public void RefusesAValueMovedToAnotherPlace()
    {
        var key = NewKey();
        var sealer = new SharedStoreSealer("StoreA", key);
        var value = sealer.Seal("Avatar", Id, "record", "value");

        foreach (var open in new Action[]
        {
            () => sealer.Open("Holon", Id, "record", value),
            () => sealer.Open("Avatar", Guid.NewGuid(), "record", value),
            () => sealer.Open("Avatar", Id, "other", value),
            () => new SharedStoreSealer("StoreB", key).Open("Avatar", Id, "record", value)
        })
            open.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void RefusesPlainChangedAndUnknownKeyValues()
    {
        var sealer = new SharedStoreSealer("StoreA", NewKey());
        var value = sealer.Seal("Avatar", Id, "record", "value");
        var start = value.IndexOf("\"ciphertext\":\"", StringComparison.Ordinal) + 14;
        var changed = value[..start] + (value[start] == 'A' ? 'B' : 'A') + value[(start + 1)..];

        foreach (var bad in new[] { null, "", "value", "{}", "oasis-shared1:", "oasis-shared1:{}", "oasis-shared1:[]", "oasis2:{}", changed })
            FluentActions.Invoking(() => sealer.Open("Avatar", Id, "record", bad)).Should().Throw<CryptographicException>();
        FluentActions.Invoking(() => new SharedStoreSealer("StoreA", NewKey()).Open("Avatar", Id, "record", value))
            .Should().Throw<CryptographicException>();
    }

    [Fact]
    public void AfterAKeyChangeEarlierValuesStillOpenAndAreStillFound()
    {
        var oldKey = NewKey();
        var before = new SharedStoreSealer("StoreA", oldKey);
        var after = new SharedStoreSealer("StoreA", NewKey(), new[] { oldKey });

        after.Open("Avatar", Id, "record", before.Seal("Avatar", Id, "record", "value")).Should().Be("value");
        after.LookupHashes("Avatar", "username", "ada").Should().HaveCount(2);
        after.LookupHashes("Avatar", "username", "ada")[1].Should().Be(before.LookupHashes("Avatar", "username", "ada")[0]);
        FluentActions.Invoking(() => before.Open("Avatar", Id, "record", after.Seal("Avatar", Id, "record", "value")))
            .Should().Throw<CryptographicException>("new values use the current key");
    }

    [Fact]
    public void LookupHashesDifferByStoreTypeAndField()
    {
        var key = NewKey();
        var sealer = new SharedStoreSealer("StoreA", key);
        var hashes = new[]
        {
            sealer.LookupHashes("Avatar", "username", "ada")[0], sealer.LookupHashes("Avatar", "email", "ada")[0],
            sealer.LookupHashes("Holon", "username", "ada")[0], new SharedStoreSealer("StoreB", key).LookupHashes("Avatar", "username", "ada")[0]
        };

        hashes.Should().OnlyHaveUniqueItems();
        sealer.LookupHashes("Avatar", "username", "ada")[0].Should().Be(hashes[0]);
        FluentActions.Invoking(() => sealer.LookupHashes("Avatar", "username", "")).Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a long passphrase that is not an encoded key at all")]
    [InlineData("c2hvcnQ=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    public void RefusesAWeakKey(string key)
    {
        SharedStoreSealer.IsUsableKey(key).Should().BeFalse();
        FluentActions.Invoking(() => new SharedStoreSealer("StoreA", key)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new SharedStoreSealer("StoreA", NewKey(), new[] { key })).Should().Throw<ArgumentException>();
        SharedStoreSealer.IsUsableKey(NewKey()).Should().BeTrue();
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("")]
    [InlineData("a b")]
    public void RefusesANameThatCouldReadAsAnotherPlace(string name) =>
        FluentActions.Invoking(() => new SharedStoreSealer("StoreA", NewKey()).Seal(name, Id, "record", "value"))
            .Should().Throw<ArgumentException>();

    [Fact]
    public void DerivesKeysWithStandardHkdf()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        SharedStoreSealer.Derive(key, "seal/StoreA").Should().Equal(HKDF.DeriveKey(HashAlgorithmName.SHA256, key, 32,
            info: System.Text.Encoding.UTF8.GetBytes("oasis/shared-store/v1/seal/StoreA")));
    }

    [Fact]
    public void OnlyPublicHolonsThatAreNotSystemRecordsMayStayReadable()
    {
        Assert.True(SharedStoreSealer.MustSeal(new NextGenSoftware.OASIS.API.Core.Holons.Holon()));
        Assert.False(SharedStoreSealer.MustSeal(new NextGenSoftware.OASIS.API.Core.Holons.Holon { IsPublic = true }));
        Assert.True(SharedStoreSealer.MustSeal(new NextGenSoftware.OASIS.API.Core.Holons.Holon
            { IsPublic = true, MetaData = new System.Collections.Generic.Dictionary<string, object> { ["HerzId"] = "x" } }));
        Assert.Throws<ArgumentNullException>(() => SharedStoreSealer.MustSeal(null));
    }

    [Fact]
    public void AnIdAlwaysGivesTheSameDerivedIdsAndEachKeyItsOwn()
    {
        static string Key() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var (first, second, id) = (Key(), Key(), Guid.NewGuid());
        var before = new SharedStoreSealer("Test", first).DerivedIds("Mutation", "operation_id", id);
        var after = new SharedStoreSealer("Test", second, new[] { first }).DerivedIds("Mutation", "operation_id", id);

        Assert.Equal(before[0], new SharedStoreSealer("Test", first).DerivedIds("Mutation", "operation_id", id)[0]);
        Assert.NotEqual(id, before[0]);
        Assert.Equal(2, after.Count);
        Assert.NotEqual(before[0], after[0]);
        Assert.Equal(before[0], after[1]);
    }
}
