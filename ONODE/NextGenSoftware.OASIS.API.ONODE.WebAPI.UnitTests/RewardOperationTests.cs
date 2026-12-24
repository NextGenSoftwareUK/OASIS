using System;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class RewardOperationTests
    {
        [Fact]
        public void The_same_key_adds_the_xp_once()
        {
            var detail = new AvatarDetail { XP = 10 };
            var id = RewardOperation.Id(Guid.NewGuid().ToString("D"));

            Assert.True(RewardOperation.AddXp(detail, 5, id));
            Assert.False(RewardOperation.AddXp(detail, 5, id));
            Assert.Equal(15, detail.XP);
        }

        [Fact]
        public void Requests_without_a_key_are_all_applied()
        {
            var detail = new AvatarDetail();

            RewardOperation.AddXp(detail, 5, RewardOperation.Id(""));
            RewardOperation.AddXp(detail, 5, RewardOperation.Id(null));
            Assert.Equal(10, detail.XP);
        }

        [Fact]
        public void A_text_key_names_the_same_operation_each_time() =>
            Assert.Equal(RewardOperation.Id("kill-7"), RewardOperation.Id("kill-7"));
    }
}
