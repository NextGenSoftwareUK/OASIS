using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Providers.NileOASIS;
using NextGenSoftware.OASIS.API.Providers.SolrOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.ProviderCoverage;

/// <summary>Solr's schema and query JSON on loopback, and Nile's refusal and lifecycle paths. Signed: Tess (Claude).</summary>
public class SolrAndNileProviderTests
{
    private static string Schema(string uniqueKey)
    {
        object Field(string name, string type, bool indexed = true, bool stored = true, bool docValues = false)
            => new { name, type, indexed, stored, docValues, multiValued = false };
        var fields = new[] { "id", "name", "username", "email", "parentHolonId" }.Select(name => Field(name, "string"))
            .Concat(new[]
            {
                Field("data_json", "string", indexed: false), Field("holonType", "pint"), Field("isDeleted", "boolean"),
                Field("_version_", "plong", false, false, true)
            }).ToArray();
        var fieldTypes = new[] { ("string", "solr.StrField"), ("pint", "solr.IntPointField"), ("plong", "solr.LongPointField"), ("boolean", "solr.BoolField") }
            .Select(pair => new { name = pair.Item1, @class = pair.Item2 }).ToArray();
        return JsonSerializer.Serialize(new { responseHeader = new { status = 0 }, schema = new { uniqueKey, fields, fieldTypes } });
    }

    private static LoopbackServer Solr(string uniqueKey) => new((request, _) =>
    {
        var path = request.Url!.AbsolutePath;
        if (path.EndsWith("/schema")) return new(200, Schema(uniqueKey));
        if (path.EndsWith("/get")) return new(200, "{\"responseHeader\":{\"status\":0},\"doc\":null}");
        if (path.EndsWith("/query")) return new(200, "{\"responseHeader\":{\"status\":0},\"response\":{\"docs\":[]}}");
        return new(404, "{}");
    });

    [Fact]
    public async Task Solr_activates_against_the_canonical_schema_and_reports_missing_records()
    {
        using var server = Solr("id");
        var provider = new SolrOASIS(server.Url, "user", "password");

        var activated = await provider.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);

        (await provider.LoadAvatarAsync(Guid.NewGuid())).IsError.Should().BeTrue();
        (await provider.LoadAvatarByUsernameAsync("nobody")).IsError.Should().BeTrue();
        (await provider.LoadAvatarByEmailAsync("nobody@example.invalid")).IsError.Should().BeTrue();
        (await provider.LoadAvatarDetailAsync(Guid.NewGuid())).IsError.Should().BeTrue();
        (await provider.LoadAllAvatarsAsync()).Result.Should().BeEmpty();
        (await provider.LoadAllAvatarDetailsAsync()).Result.Should().BeEmpty();
        (await provider.DeActivateProviderAsync()).Result.Should().BeTrue();
    }

    [Fact]
    public async Task Solr_refuses_a_schema_with_another_unique_key()
    {
        using var server = Solr("uuid");
        var provider = new SolrOASIS(server.Url);

        (await provider.ActivateProviderAsync()).IsError.Should().BeTrue();
        provider.IsProviderActivated.Should().BeFalse();
    }

    [Fact]
    public async Task Nile_reports_an_unreachable_server_and_stays_closed_after_disposal()
    {
        FluentActions.Invoking(() => new NileOASIS(" ")).Should().Throw<ArgumentException>();
        var provider = new NileOASIS("Host=127.0.0.1;Port=1;Database=oasis;Username=unit;Password=unit;Timeout=3");

        (await provider.ActivateProviderAsync()).IsError.Should().BeTrue();
        (await provider.DeActivateProviderAsync()).IsError.Should().BeFalse();
        await provider.DisposeAsync();
        provider.Dispose();
        (await provider.ActivateProviderAsync()).IsError.Should().BeTrue();
        provider.IsProviderActivated.Should().BeFalse();
    }
}
