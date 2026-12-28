using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.UnitTests;

/// <summary>A publication failure keeps the identifiers IPFS had already acknowledged, so it can be reconciled.</summary>
public class IPFSPublicationExceptionTests
{
    [Fact]
    public void RecordFailureKeepsEveryAcknowledgedCid()
    {
        var cause = new InvalidOperationException("index write failed");

        var error = new IPFSRecordPublicationException(new[] { "first", "second" }, cause);

        Assert.Equal(new[] { "first", "second" }, error.AcknowledgedRecordCids);
        Assert.Equal("first", ((INativeMutationReconciliationRequired)error).OriginalTransactionId);
        Assert.Same(cause, error.InnerException);
        Assert.Equal("only", new IPFSRecordPublicationException("only", cause).RecordCid);
    }

    [Fact]
    public void RecordFailureNeedsAnAcknowledgedCid()
    {
        Assert.Throws<ArgumentException>(() => new IPFSRecordPublicationException(Array.Empty<string>(), null!));
        Assert.Throws<ArgumentException>(() => new IPFSRecordPublicationException(new[] { " " }, null!));
    }

    [Fact]
    public void IndexFailureKeepsTheProposedAndPreviousCids()
    {
        var error = new IPFSIndexPublicationException("proposed", "previous", null!);

        Assert.Equal("proposed", error.OriginalTransactionId);
        Assert.Equal("previous", error.PreviousIndexCid);
        Assert.Throws<ArgumentException>(() => new IPFSIndexPublicationException(" ", "previous", null!));
    }
}
