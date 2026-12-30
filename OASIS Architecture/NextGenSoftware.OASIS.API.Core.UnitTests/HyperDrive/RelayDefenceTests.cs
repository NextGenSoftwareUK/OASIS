using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive
{
    public class RelayDefenceTests
    {
        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        [InlineData(3, true)]
        [InlineData(4, false)]
        [InlineData(5, false)]
        public void RadioCheckNeedsCurrentAdultShieldAndScopedVisit(int step,bool allowed)
        {
            var id=System.Guid.NewGuid();
            var cmd=new CrossTimeCommand { Action="CheckRelayPark",SessionId=id,OperationId=id,
                VisitId=System.Guid.NewGuid(),Revision=step };
            bool Check()=>CrossTimeManager.RadioCheckAllowed(cmd,true,"BlueDoor",step);
            Assert.Equal(allowed,Check());
            Assert.Equal(0,CrossTimeManager.RelayTarget(cmd.Action));
            Assert.False(CrossTimeManager.RadioCheckAllowed(cmd,false,"BlueDoor",step));
            Assert.False(CrossTimeManager.RadioCheckAllowed(cmd,true,"BlueOpened",step));
            Assert.False(CrossTimeManager.RadioCheckAllowed(cmd,true,"BlueDoor",step+1));
            cmd.SessionId=System.Guid.NewGuid();
            Assert.False(Check());
            cmd.SessionId=id;
            cmd.VisitId=System.Guid.Empty;
            Assert.False(Check());
        }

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
