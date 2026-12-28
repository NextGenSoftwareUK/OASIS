using System.Collections.Concurrent;
using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.VercelKVOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.ProviderCoverage;

// The WebAPI namespace has its own Avatar entity, which would win over the using above.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>The Vercel KV provider over the Upstash REST command protocol on loopback. Signed: Tess (Claude).</summary>
public class VercelKvProviderRoundTripTests
{
    private readonly ConcurrentDictionary<string, string> _store = new();

    private LoopbackServer.Reply Answer(System.Net.HttpListenerRequest request, string body)
    {
        if (request.Headers["Authorization"] != "Bearer unit-token")
            return new(401, "{\"error\":\"WRONGPASS\"}");
        var command = JsonSerializer.Deserialize<string[]>(body)!;
        object? result = command[0] switch
        {
            "PING" => "PONG",
            "GET" => _store.TryGetValue(command[1], out var value) ? value : null,
            "SET" => Set(command[1], command[2]),
            "DEL" => _store.TryRemove(command[1], out _) ? 1 : 0,
            "SCAN" => new object[] { "0", Matching(command[3]) },
            _ => throw new InvalidOperationException("ERR unknown command " + command[0])
        };
        return new(200, JsonSerializer.Serialize(new { result }));
    }

    private string Set(string key, string value) { _store[key] = value; return "OK"; }

    private string[] Matching(string pattern)
    {
        var prefix = System.Text.RegularExpressions.Regex.Replace(pattern[..^1], @"\\(.)", "$1");
        return _store.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
    }

    [Fact]
    public async Task Records_round_trip_through_the_rest_commands()
    {
        using var server = new LoopbackServer(Answer);
        using var provider = new VercelKVOASIS(server.Url, "unit-token");
        var activated = await provider.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);

        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "kv-user", Email = "kv@example.invalid" };
        var saved = await provider.SaveAvatarAsync(avatar);
        saved.IsError.Should().BeFalse(saved.Message);
        (await provider.LoadAvatarAsync(avatar.Id)).Result.Username.Should().Be("kv-user");

        var holon = new Holon { Id = Guid.NewGuid(), Name = "kv-holon" };
        var savedHolon = await provider.SaveHolonAsync(holon);
        savedHolon.IsError.Should().BeFalse(savedHolon.Message);
        (await provider.LoadHolonAsync(holon.Id)).Result.Name.Should().Be("kv-holon");
        (await provider.LoadAllHolonsAsync()).Result.Should().Contain(h => h.Id == holon.Id);
    }

    [Fact]
    public async Task A_refused_token_leaves_the_provider_inactive()
    {
        using var server = new LoopbackServer(Answer);
        using var provider = new VercelKVOASIS(server.Url, "wrong-token");

        (await provider.ActivateProviderAsync()).IsError.Should().BeTrue();
        provider.IsProviderActivated.Should().BeFalse();
    }

    [Theory]
    [InlineData("", "token")]
    [InlineData("http://127.0.0.1:1", "")]
    public void Blank_settings_are_refused(string url, string token)
        => FluentActions.Invoking(() => new VercelKVOASIS(url, token)).Should().Throw<ArgumentException>();
}
