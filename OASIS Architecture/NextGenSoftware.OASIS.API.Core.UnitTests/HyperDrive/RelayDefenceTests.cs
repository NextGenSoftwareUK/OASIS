using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive
{
    public class RelayDefenceTests
    {
        [Theory]
        [InlineData("Wrapper", 2)]
        [InlineData("Can", 3)]
        [InlineData("Bag", 4)]
        public void DefenceRequiresASecondParkAndSharesPuzzleProgress(string piece, int target)
        {
            Assert.True(CrossTimeManager.RequiresRelaySite("Guard" + piece));
            Assert.False(CrossTimeManager.RequiresRelaySite("Clear" + piece));
            Assert.Equal(target, CrossTimeManager.RelayTarget("Guard" + piece));
            Assert.Equal(target, CrossTimeManager.RelayTarget("Clear" + piece));
            Assert.Equal(0, CrossTimeManager.RelayTarget("GuardCard"));
            Assert.True(CrossTimeManager.RequiresRelaySite("RelayPark"));
        }
    }
}
