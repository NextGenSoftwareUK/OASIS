using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Contracts for the HolonManager methods reviewed in PUBLIC_MANAGER_METHOD_REVIEW_2026-12-07.md. Part of the messaging
/// class because the V2 provider registry allows one SQLite instance per process.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    private static OASISResult<Dictionary<string, object>> Set(string value) =>
        new(new Dictionary<string, object> { ["choice"] = value });

    [Fact]
    public async Task ConditionalSettings_CreateThenUpdate_DecideFromTheStoredValue_AndBothReadsSeeIt()
    {
        var empty = await _holons.ReadAllSettingsFromWriteAuthorityAsync(_alice, "manifest");
        Assert.False(empty.IsError, empty.Message);
        Assert.Empty(empty.Result);

        var created = await _holons.SaveSettingsConditionallyAsync(_alice, "manifest", before => Set("first"));
        Assert.False(created.IsError, created.Message);
        string? seen = null;
        var updated = await _holons.SaveSettingsConditionallyAsync(_alice, "manifest", before =>
        {
            seen = before["choice"].ToString();
            return Set("second");
        });
        Assert.False(updated.IsError, updated.Message);
        Assert.Equal("first", seen);

        var authority = await _holons.ReadAllSettingsFromWriteAuthorityAsync(_alice, "manifest");
        var ordinary = await _holons.ReadAllSettingsAsync(_alice, "manifest");
        Assert.Equal("second", authority.Result["choice"].ToString());
        Assert.Equal("second", ordinary.Result["choice"].ToString());
    }

    [Fact]
    public async Task ConditionalSettings_RefuseAWriteDecidedFromAStaleRevision()
    {
        Assert.False((await _holons.SaveSettingsConditionallyAsync(_alice, "race", before => Set("base"))).IsError);

        var stale = await _holons.SaveSettingsConditionallyAsync(_alice, "race", before =>
        {
            // A second writer commits between this decision's read and its write.
            var winner = Task.Run(() => _holons.SaveSettingsConditionallyAsync(_alice, "race", _ => Set("winner")))
                .GetAwaiter().GetResult();
            Assert.False(winner.IsError, winner.Message);
            return Set("loser");
        });

        Assert.True(stale.IsError);
        Assert.Equal("winner", (await _holons.ReadAllSettingsAsync(_alice, "race")).Result["choice"].ToString());
    }

    [Fact]
    public async Task ReplicationStatus_RejectsBadInput_AndReportsAnUnreplicatedOperation()
    {
        var invalid = await _holons.ReadReplicationStatusAsync(Guid.Empty, _alice, TimeSpan.Zero);
        var tooLong = await _holons.ReadReplicationStatusAsync(Guid.NewGuid(), _alice, TimeSpan.FromSeconds(31));
        var unknown = await _holons.ReadReplicationStatusAsync(Guid.NewGuid(), _alice, TimeSpan.Zero);

        Assert.Equal("COSMIC_REPLICATION_STATUS_INVALID", invalid.ErrorCode);
        Assert.Equal("COSMIC_REPLICATION_STATUS_INVALID", tooLong.ErrorCode);
        Assert.False(unknown.IsError, unknown.Message);
        Assert.Equal("notReplicated", unknown.Result.Status);
    }
}
