using System;
using System.Security.Cryptography;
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
        public void RegistrationLedger_AfterItsWindow_AdmitsRegistrationsAgain()
        {
            var now = new DateTime(2026, 12, 22, 9, 0, 0, DateTimeKind.Utc);
            var ledger = new ONETNodeRegistrationLedger(maximumPerSource: 8, maximumTotal: 4096, utcNow: () => now);
            for (var i = 0; i < 4096; i++)
                ledger.Admit($"198.51.{i / 256}.{i % 256}", $"node-{i}").IsError.Should().BeFalse();
            ledger.Admit("203.0.113.1", "late").IsError.Should().BeTrue("the total is reached");

            now += ONETNodeRegistrationLedger.DefaultWindow + TimeSpan.FromMinutes(1);

            ledger.Admit("203.0.113.1", "late").IsError.Should().BeFalse("registrations older than the window no longer count");
            ledger.Total.Should().Be(1);
        }

        [Fact]
        public void RegistrationLedger_CountsAnIPv6CallerByItsSlash64()
        {
            var ledger = new ONETNodeRegistrationLedger(maximumPerSource: 2, maximumTotal: 10);
            ledger.Admit("2001:db8:1:2::1", "a").IsError.Should().BeFalse();
            ledger.Admit("2001:db8:1:2::2", "b").IsError.Should().BeFalse();
            ledger.Admit("2001:db8:1:2:ffff::9", "c").IsError.Should().BeTrue("every address in one /64 is one caller");
            ledger.Admit("2001:db8:1:3::1", "c").IsError.Should().BeFalse("another /64 is another caller");
        }

        [Fact]
        public void NodeKeyTable_WhenFull_MakesRoomByDroppingAnUnusedRemoteKey_NotAConnectedOne()
        {
            var security = new ONETSecurity(storageProvider: null);
            security.UnusedKeyLifetime = TimeSpan.Zero;
            string firstId = null;
            string connectedId = null;
            for (var i = 0; i < ONETSecurity.MaxRegisteredNodeKeys; i++)
            {
                using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var key = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
                var id = ONETSecurity.DeriveNodeId(key);
                if (i == 0) firstId = id;
                if (i == 1) connectedId = id;
                security.RegisterNodePublicKey(id, key).Should().BeTrue();
            }
            security.IsPeerConnected = id => id == connectedId;
            security.IsPeerConnected(firstId).Should().BeFalse();

            using var extra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var extraKey = Convert.ToBase64String(extra.ExportSubjectPublicKeyInfo());
            security.RegisterNodePublicKey(ONETSecurity.DeriveNodeId(extraKey), extraKey).Should().BeTrue("an unused remote key makes room");
            security.GetNodePublicKey(connectedId).Should().NotBeEmpty("a connected peer's key is never evicted");
        }

        [Fact]
        public void NodeKeyTable_WhenFullOfFreshKeys_RefusesANewOne()
        {
            var security = new ONETSecurity(storageProvider: null);
            for (var i = 0; i < ONETSecurity.MaxRegisteredNodeKeys; i++)
            {
                using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var key = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
                security.RegisterNodePublicKey(ONETSecurity.DeriveNodeId(key), key).Should().BeTrue();
            }
            using var extra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var extraKey = Convert.ToBase64String(extra.ExportSubjectPublicKeyInfo());
            security.RegisterNodePublicKey(ONETSecurity.DeriveNodeId(extraKey), extraKey).Should().BeFalse("recent keys are not evicted");
        }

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
