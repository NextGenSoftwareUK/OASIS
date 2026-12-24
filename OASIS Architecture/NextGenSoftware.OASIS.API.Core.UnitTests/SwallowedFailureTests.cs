using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class SwallowedFailureTests
    {
        [Fact]
        public async Task ARollbackThatReturnsAnErrorIsReportedForManualAction()
        {
            var text = await CrossChainBridgeManager.DescribeRollbackAsync(
                () => Task.FromResult(new OASISResult<string> { IsError = true, Message = "chain offline" }), "returning 5 to abc");

            Assert.Contains("CRITICAL", text);
            Assert.Contains("chain offline", text);
            Assert.Contains("returning 5 to abc", text);
        }

        [Fact]
        public async Task ARollbackThatThrowsIsReportedForManualAction()
        {
            var text = await CrossChainBridgeManager.DescribeRollbackAsync<string>(
                () => throw new InvalidOperationException("boom"), "unlocking NFT 7");

            Assert.Contains("CRITICAL", text);
            Assert.Contains("boom", text);
        }

        [Fact]
        public async Task ARollbackThatWorksSaysSo()
        {
            var text = await CrossChainBridgeManager.DescribeRollbackAsync(
                () => Task.FromResult(new OASISResult<string>()), "returning 5 to abc");

            Assert.DoesNotContain("CRITICAL", text);
            Assert.Contains("Rolled back", text);
        }

        [Fact]
        public async Task AParentThatCannotBeLoadedIsDeniedAndRecorded()
        {
            var actor = Guid.NewGuid();
            var parent = Guid.NewGuid();
            var child = new Holon { Id = Guid.NewGuid(), ParentHolonId = parent, CreatedByAvatarId = Guid.NewGuid() };
            var resolver = new HolonAccessResolver(actor);

            await resolver.PrimeAsync(new[] { child }, id => throw new TimeoutException("store down"),
                holon => Task.FromResult(Enumerable.Empty<IHolon>()));

            Assert.Contains(resolver.LoadFailures, failure => failure.Contains(parent.ToString()) && failure.Contains("store down"));
        }
    }
}
