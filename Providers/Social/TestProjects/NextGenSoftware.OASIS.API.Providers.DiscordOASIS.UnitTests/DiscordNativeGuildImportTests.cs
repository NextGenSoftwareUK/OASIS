using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.DiscordOASIS.UnitTests;

[TestClass]
public sealed class DiscordNativeGuildImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactPublicInviteGuildPairsAndProjectsNames()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "discord-public-guild";
        const string python = "267624335836053506";
        const string godot = "1235157165589794909";
        var connection = For(new Invite("python", python), new Invite("godotengine", godot));
        var reader = new DiscordNativeGuildReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(godot, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(python, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projection = await reader.QueryNativeRecordsAsync(source, "DiscordGuildId", python, ["name"], 1, connection);
        Assert.IsFalse(projection.IsError, projection.Message);
        var row = projection.Result.Single();
        Assert.AreEqual(python, row.NativeKey);
        Assert.AreEqual("Python", row.Fields["name"]);
        Assert.IsFalse(row.Fields.ContainsKey("DiscordGuildId"));

        var wrongGuild = For(new Invite("python", godot));
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1, wrongGuild)).IsError);
        var changed = For(new Invite("python", python));
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
    }

    private static NativeConnection For(params Invite[] invites) => new()
    {
        ["invites"] = JsonSerializer.Serialize(invites, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
    };

    private sealed record Invite(string Code, string GuildId);
}
