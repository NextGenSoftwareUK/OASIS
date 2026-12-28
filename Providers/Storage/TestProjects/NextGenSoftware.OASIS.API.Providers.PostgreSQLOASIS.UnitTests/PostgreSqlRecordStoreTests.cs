using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.UnitTests;

[TestClass]
public class PostgreSqlRecordStoreTests
{
    private static Dictionary<string, string> Settings(string fsync = "on", string pages = "on", string commit = "on", string standby = "off") =>
        new() { ["fsync"] = fsync, ["full_page_writes"] = pages, ["synchronous_commit"] = commit, ["in_hot_standby"] = standby };

    [TestMethod]
    public void Durable_primary_may_take_saves_and_vote()
    {
        var capabilities = PostgreSQLOASIS.CapabilitiesFor(Settings());
        Assert.IsTrue(capabilities.CanTakeCopies);
        Assert.IsTrue(capabilities.CanTakeSaves);
        Assert.IsTrue(capabilities.CanVote);
    }

    [DataTestMethod]
    [DataRow("off", "on", "on")]
    [DataRow("on", "off", "on")]
    [DataRow("on", "on", "off")]
    public void A_server_that_may_lose_writes_takes_no_saves(string fsync, string pages, string commit)
    {
        var capabilities = PostgreSQLOASIS.CapabilitiesFor(Settings(fsync, pages, commit));
        Assert.IsFalse(capabilities.SurvivesRestart);
        Assert.IsFalse(capabilities.CanTakeSaves);
    }

    [TestMethod]
    public void A_standby_and_a_server_that_reports_nothing_get_no_abilities()
    {
        Assert.IsFalse(PostgreSQLOASIS.CapabilitiesFor(Settings(standby: "on")).CanTakeCopies);
        var unknown = PostgreSQLOASIS.CapabilitiesFor(new Dictionary<string, string>());
        Assert.IsFalse(unknown.CanTakeCopies);
        Assert.IsFalse(unknown.SurvivesRestart);
    }

    [TestMethod]
    public void Before_activation_nothing_is_claimed()
    {
        var capabilities = new PostgreSQLOASIS("Host=127.0.0.1").RecordStoreCapabilities;
        Assert.IsFalse(capabilities.CanTakeCopies);
        Assert.IsFalse(capabilities.IsPrivate);
    }

    [TestMethod]
    public void Prefix_upper_bound_raises_the_last_byte_and_leaves_the_prefix_alone()
    {
        var prefix = new byte[] { 1, 2 };
        CollectionAssert.AreEqual(new byte[] { 1, 3 }, PostgreSQLOASIS.PrefixUpperBound(prefix));
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, prefix);
        Assert.ThrowsException<ArgumentException>(() => PostgreSQLOASIS.PrefixUpperBound(Array.Empty<byte>()));
    }

    [TestMethod]
    public void Only_lost_connections_and_shutdowns_leave_a_write_unknown()
    {
        PostgresException Server(string state) => new("m", "ERROR", "ERROR", state);
        Assert.IsTrue(PostgreSQLOASIS.LeavesOutcomeUnknown(Server("57P01")));
        Assert.IsTrue(PostgreSQLOASIS.LeavesOutcomeUnknown(Server("08006")));
        Assert.IsTrue(PostgreSQLOASIS.LeavesOutcomeUnknown(Server("40003")));
        Assert.IsFalse(PostgreSQLOASIS.LeavesOutcomeUnknown(Server("22001")));
        Assert.IsTrue(PostgreSQLOASIS.LeavesOutcomeUnknown(new NpgsqlException()));
        Assert.IsTrue(PostgreSQLOASIS.LeavesOutcomeUnknown(new OperationCanceledException()));
        Assert.IsFalse(PostgreSQLOASIS.LeavesOutcomeUnknown(new InvalidOperationException()));
    }

    [TestMethod]
    public async Task Bad_arguments_are_refused_before_any_connection()
    {
        var store = new PostgreSQLOASIS("Host=127.0.0.1;Port=1");
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => store.GetAsync(""));
        await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => store.CreateIfAbsentAsync("a", null!));
        await Assert.ThrowsExceptionAsync<ArgumentException>(() => store.DeleteIfRevisionAsync("a", ""));
        await Assert.ThrowsExceptionAsync<ArgumentOutOfRangeException>(() => store.ListIdsAsync("", null!, 0));
    }
}
