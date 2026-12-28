using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.UnitTests;

[TestClass]
public class ValKeyRecordStoreTests
{
    private static Dictionary<string, string> Settings(string appendOnly = "yes", string sync = "always",
        string memory = "0", string policy = "noeviction", string primaries = "1") =>
        new()
        {
            ["appendonly"] = appendOnly, ["appendfsync"] = sync, ["maxmemory"] = memory,
            ["maxmemory-policy"] = policy, ["primaries"] = primaries
        };

    [TestMethod]
    public void A_server_that_syncs_every_write_may_take_saves_and_vote()
    {
        var capabilities = ValKeyOASIS.CapabilitiesFor(Settings());
        Assert.IsTrue(capabilities.CanTakeSaves);
        Assert.IsTrue(capabilities.CanVote);
    }

    [DataTestMethod]
    [DataRow("no", "always", "0", "noeviction")]
    [DataRow("yes", "everysec", "0", "noeviction")]
    [DataRow("yes", "no", "0", "noeviction")]
    [DataRow("yes", "always", "100mb", "allkeys-lru")]
    public void A_server_that_may_lose_writes_takes_no_saves(string appendOnly, string sync, string memory, string policy)
    {
        var capabilities = ValKeyOASIS.CapabilitiesFor(Settings(appendOnly, sync, memory, policy));
        Assert.IsFalse(capabilities.SurvivesRestart);
        Assert.IsFalse(capabilities.CanTakeSaves);
    }

    [TestMethod]
    public void No_primary_or_no_report_means_no_abilities()
    {
        Assert.IsFalse(ValKeyOASIS.CapabilitiesFor(Settings(primaries: "0")).CanTakeCopies);
        Assert.IsFalse(ValKeyOASIS.CapabilitiesFor(new Dictionary<string, string>()).CanTakeCopies);
    }

    [TestMethod]
    public void Only_failures_that_leave_the_answer_unheard_are_unknown()
    {
        Assert.IsTrue(ValKeyOASIS.LeavesOutcomeUnknown(new OperationCanceledException()));
        Assert.IsTrue(ValKeyOASIS.LeavesOutcomeUnknown(new TimeoutException()));
        Assert.IsTrue(ValKeyOASIS.LeavesOutcomeUnknown(new RedisConnectionException(ConnectionFailureType.SocketFailure, "lost")));
        Assert.IsFalse(ValKeyOASIS.LeavesOutcomeUnknown(new InvalidOperationException("an error reply")));
    }
}
