using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

[TestClass]
public sealed class MongoTransactionRetryTests
{
    private Func<int,CancellationToken,Task> _delay;
    [TestInitialize] public void Init() { _delay = MongoTransactionRetry.Delay; MongoTransactionRetry.Delay = (_, _) => Task.CompletedTask; }
    [TestCleanup] public void Done() => MongoTransactionRetry.Delay = _delay;

    private static OASISResult<bool> Fail() => new() { IsError = true, ErrorCode = "OASIS_LIFECYCLE_CONFLICT", Message = "Mongo holon save transaction failed." };
    private static OASISResult<bool> Ok() => new() { Result = true, IsSaved = true };

    [TestMethod]
    public async Task TransientConflictThenSuccessSucceeds()
    {
        var calls = 0;
        var result = await MongoTransactionRetry.RunAsync(true, state =>
        { calls++; if (calls < 3) { state.TransientConflict = true; return Task.FromResult(Fail()); } return Task.FromResult(Ok()); }, CancellationToken.None);
        Assert.IsFalse(result.IsError); Assert.AreEqual(3, calls);
    }

    [TestMethod]
    public async Task ConflictBeyondLimitReturnsRetryableMessageAndKeepsCode()
    {
        var calls = 0;
        var result = await MongoTransactionRetry.RunAsync(true, state => { calls++; state.TransientConflict = true; return Task.FromResult(Fail()); }, CancellationToken.None);
        Assert.AreEqual(MongoTransactionRetry.MaxAttempts, calls);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual(MongoTransactionRetry.ExhaustedMessage, result.Message);
        Assert.AreEqual("OASIS_LIFECYCLE_CONFLICT", result.ErrorCode);
    }

    [TestMethod]
    public async Task NonTransientFailureIsNotRetried_RevisionConflictAndCommitAttempted()
    {
        var calls = 0; // TransientConflict stays false: revision conflicts and commit-attempted failures never set it
        var result = await MongoTransactionRetry.RunAsync(true, _ => { calls++; return Task.FromResult(Fail()); }, CancellationToken.None);
        Assert.AreEqual(1, calls); Assert.IsTrue(result.IsError); Assert.AreEqual("Mongo holon save transaction failed.", result.Message);
    }

    [DataTestMethod]
    [DataRow("COSMIC_CONCURRENCY_CONFLICT", false, "stale revision")]
    [DataRow("HYPERDRIVE_PAYLOAD_INVALID", false, "payload invalid")]
    [DataRow("COSMIC_REPLICA_LINEAGE_CONFLICT", false, "replica lineage")]
    [DataRow("COSMIC_WRITE_RECONCILIATION_REQUIRED", true, "commit outcome unknown")]
    [DataRow(null, false, "write failed")]
    public void SaveFailureMessageNamesCauseAndKeepsTransactionWord(string code, bool committed, string expected)
    {
        var text = MongoTransactionRetry.SaveFailureMessage(code, new InvalidOperationException(), committed);
        StringAssert.Contains(text, expected);
        StringAssert.Contains(text, "transaction");
        Assert.IsFalse(text.Contains("import"));
    }

    [TestMethod]
    public async Task ExternalEffectsAreNotRetried()
    {
        var calls = 0;
        await MongoTransactionRetry.RunAsync(true, state => { calls++; state.TransientConflict = true; state.ExternalEffects = true; return Task.FromResult(Fail()); }, CancellationToken.None);
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task AmbientTransactionIsNotRetried()
    {
        var calls = 0;
        await MongoTransactionRetry.RunAsync(false, state => { calls++; state.TransientConflict = true; return Task.FromResult(Fail()); }, CancellationToken.None);
        Assert.AreEqual(1, calls);
    }
}
