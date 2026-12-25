using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// The node log keeps only its newest lines, each of bounded length, so a long-running node's memory does not grow
    /// with every logged event; the node configuration holds a bounded number of keys; and ONET security offers no
    /// "secure session" that only checks this node's own keys against themselves.
    /// </summary>
    public class ONODEAndONETBoundsTests
    {
        [Fact]
        public async Task NodeLog_KeepsOnlyTheNewestLinesAndDropsTheOldest()
        {
            var onode = new ONODEManager(storageProvider: null);

            for (int i = 0; i < 1500; i++)
                (await onode.UpdateNodeConfigAsync(new Dictionary<string, object> { ["k"] = i })).IsError.Should().BeFalse();

            var logs = await onode.GetNodeLogsAsync(int.MaxValue);

            logs.IsError.Should().BeFalse(logs.Message);
            logs.Result.Count.Should().BeLessThanOrEqualTo(1000, "the node log is a fixed-size ring");
            logs.Result.Should().NotContain(l => l.Contains("ONODE Manager initialized"), "the oldest lines are dropped first");
            logs.Result.Last().Should().Contain("Node configuration updated");
        }

        [Fact]
        public async Task NodeLog_ANonPositiveLineCountReturnsNothingRatherThanFailing()
        {
            var onode = new ONODEManager(storageProvider: null);

            var none = await onode.GetNodeLogsAsync(0);
            var negative = await onode.GetNodeLogsAsync(-5);

            none.IsError.Should().BeFalse();
            none.Result.Should().BeEmpty();
            negative.IsError.Should().BeFalse();
            negative.Result.Should().BeEmpty();
        }

        [Fact]
        public async Task NodeLog_ConcurrentWritersNeverCorruptTheLog()
        {
            var onode = new ONODEManager(storageProvider: null);

            await Task.WhenAll(Enumerable.Range(0, 64).Select(i => Task.Run(async () =>
            {
                for (int j = 0; j < 50; j++)
                    await onode.UpdateNodeConfigAsync(new Dictionary<string, object> { [$"k{i % 8}"] = j });
            })));

            var logs = await onode.GetNodeLogsAsync(int.MaxValue);
            logs.IsError.Should().BeFalse(logs.Message);
            logs.Result.Count.Should().Be(ONODEManager.MaxNodeLogLines);
            logs.Result.Should().OnlyContain(l => l != null);
        }

        [Fact]
        public async Task NodeConfig_HoldsABoundedNumberOfKeys()
        {
            var onode = new ONODEManager(storageProvider: null);
            var many = Enumerable.Range(0, ONODEManager.MaxNodeConfigEntries + 1).ToDictionary(i => $"key{i}", i => (object)i);

            var tooMany = await onode.UpdateNodeConfigAsync(many);
            var config = await onode.GetNodeConfigAsync();

            tooMany.IsError.Should().BeTrue();
            config.Result.Should().BeEmpty("a refused update changes nothing");
        }

        [Fact]
        public void ONETSecurity_OffersNoSessionHandshakeThatOnlyChecksItsOwnKeys()
        {
            typeof(ONETSecurity).GetMethod("EstablishSecureConnectionAsync").Should().BeNull();
            typeof(ONETSecurity).GetMethod("EncryptMessageAsync").Should().BeNull();
            typeof(ONETSecurity).GetMethod("DecryptMessageAsync").Should().BeNull();
            typeof(ONETSecurity).Assembly.GetType("NextGenSoftware.OASIS.API.ONODE.Core.Network.SecuritySession").Should().BeNull();
        }
    }
}
