using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// The node key, registration, peer and consensus tables are bounded, so registrations cannot grow them without limit.
    /// </summary>
    public class ONETNodeAdmissionLimitTests
    {
        [Fact]
        public async Task Consensus_StopsEnrollingNewMembersAtTheLimit_ButKeepsExistingOnes()
        {
            var consensus = new ONETConsensus(storageProvider: null);
            // 512 = ONETConsensus.MaxConsensusMembers (written as a number so this test also runs against code without the limit).
            for (var i = 0; i < 512; i++)
                (await consensus.AddConsensusNodeAsync($"node-{i}", 1, new List<string>())).IsError.Should().BeFalse();

            var refused = await consensus.AddConsensusNodeAsync("one-too-many", 1, new List<string>());

            refused.IsError.Should().BeTrue();
            refused.ErrorCode.Should().Be("ONET_CONSENSUS_MEMBER_LIMIT");
            consensus.IsMember("one-too-many").Should().BeFalse();
            (await consensus.AddConsensusNodeAsync("node-0", 1, new List<string>())).IsError.Should().BeFalse(
                "an existing member is refreshed, not refused");
        }

        [Fact]
        public void Security_StopsAcceptingNewNodeKeysAtTheLimit_ButKeepsKnownOnes()
        {
            var security = new ONETSecurity(storageProvider: null);
            string firstId = null!, firstKey = null!;
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            // 10000 = ONETSecurity.MaxRegisteredNodeKeys.
            for (var i = 0; i < 10000; i++)
            {
                // A fresh key pair per node: node ids are the SHA-256 of the public key.
                ecdsa.GenerateKey(ECCurve.NamedCurves.nistP256);
                var publicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
                var nodeId = ONETSecurity.DeriveNodeId(publicKey)!;
                security.RegisterNodePublicKey(nodeId, publicKey).Should().BeTrue();
                if (i == 0) { firstId = nodeId; firstKey = publicKey; }
            }

            ecdsa.GenerateKey(ECCurve.NamedCurves.nistP256);
            var extraKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());

            security.RegisterNodePublicKey(ONETSecurity.DeriveNodeId(extraKey)!, extraKey).Should().BeFalse();
            security.RegisterNodePublicKey(firstId, firstKey).Should().BeTrue("a known key is kept");
        }
    }
}
