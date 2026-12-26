using System;
using System.Collections.Generic;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>The trigger counters live in one reserved record per hotspot, never in the hotspot's own (owner-writable) metadata.</summary>
    public class GeoHotSpotTriggerStateTests
    {
        [Fact]
        public void A_hotspot_has_exactly_one_state_record_id_and_two_hotspots_never_share_one()
        {
            Guid a = Guid.NewGuid(), b = Guid.NewGuid();
            GeoHotSpotTriggerService.TriggerStateRecordId(a).Should().Be(GeoHotSpotTriggerService.TriggerStateRecordId(a));
            GeoHotSpotTriggerService.TriggerStateRecordId(a).Should().NotBe(GeoHotSpotTriggerService.TriggerStateRecordId(b));
            GeoHotSpotTriggerService.TriggerStateRecordId(a).Should().NotBe(a);
        }

        [Fact]
        public void Eligibility_ignores_counters_planted_in_the_hotspots_own_metadata()
        {
            Guid avatar = Guid.NewGuid();
            var hotSpot = new GeoHotSpot
            {
                Id = Guid.NewGuid(), AllowOtherPlayersToAlsoCollect = true, PlayerSpawnQuantity = 1,
                MetaData = new Dictionary<string, object> { ["GeoHotSpotTriggerStateV1"] = "{\"PlayerCounts\":{\"" + avatar.ToString("D") + "\":99}}" }
            };

            GeoHotSpotTriggerService.GetEligibility(hotSpot, avatar, DateTime.UtcNow, new GeoHotSpotTriggerService.GeoHotSpotTriggerState())
                .CanTrigger.Should().BeTrue();
        }

        [Fact]
        public void Eligibility_follows_the_stored_counters()
        {
            Guid avatar = Guid.NewGuid();
            var hotSpot = new GeoHotSpot { Id = Guid.NewGuid(), AllowOtherPlayersToAlsoCollect = true, PlayerSpawnQuantity = 1 };
            var state = new GeoHotSpotTriggerService.GeoHotSpotTriggerState { GlobalCount = 1 };
            state.PlayerCounts[avatar.ToString("D")] = 1;

            GeoHotSpotTriggerService.GetEligibility(hotSpot, avatar, DateTime.UtcNow, state).CanTrigger.Should().BeFalse();
        }
    }
}
