using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>The ledger that bounds node registrations per caller address and in total.</summary>
    public class ONETNodeRegistrationLedgerTests
    {
        [Fact]
        public void RegistrationLedger_RefusesASourcePastItsLimit_AndCountsARepeatOnce()
        {
            var ledger = new ONETNodeRegistrationLedger(maximumPerSource: 2, maximumTotal: 10);

            ledger.Admit("198.51.100.1", "a").IsError.Should().BeFalse();
            ledger.Admit("198.51.100.1", "a").IsError.Should().BeFalse("registering the same node again is free");
            ledger.Admit("198.51.100.1", "b").IsError.Should().BeFalse();
            var refused = ledger.Admit("198.51.100.1", "c");

            refused.IsError.Should().BeTrue();
            refused.ErrorCode.Should().Be(ONETNodeRegistrationLedger.SourceLimitErrorCode);
            ledger.CountFor("198.51.100.1").Should().Be(2);
            ledger.Admit("198.51.100.2", "c").IsError.Should().BeFalse("the limit is per source");
        }

        [Fact]
        public void RegistrationLedger_RefusesEveryoneOnceTheTotalIsReached_AndReleaseFreesASlot()
        {
            var ledger = new ONETNodeRegistrationLedger(maximumPerSource: 1, maximumTotal: 3);
            for (var i = 0; i < 3; i++)
                ledger.Admit($"198.51.100.{i}", $"node-{i}").IsError.Should().BeFalse();

            var refused = ledger.Admit("198.51.100.9", "node-9");
            refused.IsError.Should().BeTrue();
            refused.ErrorCode.Should().Be(ONETNodeRegistrationLedger.TotalLimitErrorCode);

            ledger.Release("198.51.100.0", "node-0");
            ledger.Total.Should().Be(2);
            ledger.Admit("198.51.100.9", "node-9").IsError.Should().BeFalse();
        }

        [Fact]
        public void Limits_AreTheDocumentedValues()
        {
            ONETManager.MaxNodeRegistrationsPerSource.Should().Be(8);
            ONETManager.MaxNodeRegistrations.Should().Be(4096);
            ONETConsensus.MaxConsensusMembers.Should().Be(512);
            ONETProtocol.MaxConnectedNodes.Should().Be(ONETConsensus.MaxConsensusMembers);
            ONETSecurity.MaxRegisteredNodeKeys.Should().Be(10000);
        }
    }
}
