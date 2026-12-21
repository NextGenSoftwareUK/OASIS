using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// GET /api/oapps reported loadedCount 5 with an empty result: the counts described the raw
    /// provider load, not the visible list. Holons without a STARNET id were also merged into the
    /// previous holon's version group and silently dropped.
    /// </summary>
    public class STARNETManagerBaseVersionFilterTests
    {
        private const string IdName = "OAPPId";
        private static readonly Guid Owner = Guid.NewGuid();

        private sealed class FakeHolon : NextGenSoftware.OASIS.API.ONODE.Core.Holons.OAPP { }

        private static FakeHolon Holon(Guid? starnetId, string version, bool published)
        {
            var holon = new FakeHolon { Id = Guid.NewGuid() };
            if (starnetId != null)
                holon.MetaData[IdName] = starnetId.Value.ToString();
            var dna = new Mock<ISTARNETDNA>();
            dna.SetupGet(d => d.Version).Returns(version);
            dna.SetupGet(d => d.PublishedOnSTARNET).Returns(published);
            dna.SetupGet(d => d.CreatedByAvatarId).Returns(Owner);
            dna.SetupGet(d => d.PublishedOn).Returns(published ? DateTime.UtcNow : DateTime.MinValue);
            holon.STARNETDNA = dna.Object;
            return holon;
        }

        private static OASISResult<IEnumerable<FakeHolon>> Loaded(params FakeHolon[] holons)
            => new OASISResult<IEnumerable<FakeHolon>> { Result = holons, LoadedCount = holons.Length };

        [Fact]
        public void Loaded_count_matches_the_visible_list_for_anonymous_callers()
        {
            var result = OAPPManager.FilterResultsForVersion(IdName, Guid.Empty,
                Loaded(Holon(Guid.NewGuid(), "1.0.0", false), Holon(Guid.NewGuid(), "1.0.0", false), Holon(Guid.NewGuid(), "1.0.0", true)));

            result.Result.Should().HaveCount(1);
            result.LoadedCount.Should().Be(1);
        }

        [Fact]
        public void Unpublished_drafts_are_hidden_from_anonymous_callers_and_counted_as_zero()
        {
            var result = OAPPManager.FilterResultsForVersion(IdName, Guid.Empty, Loaded(Holon(Guid.NewGuid(), "1.0.0", false)));

            result.Result.Should().BeEmpty();
            result.LoadedCount.Should().Be(0);
        }

        [Fact]
        public void Holons_without_a_STARNET_id_are_not_merged_into_the_previous_holon()
        {
            var result = OAPPManager.FilterResultsForVersion(IdName, Guid.Empty,
                Loaded(Holon(Guid.NewGuid(), "1.0.0", true), Holon(null, "1.0.0", true), Holon(null, "1.0.0", true)));

            result.Result.Should().HaveCount(3);
        }

        [Fact]
        public void Only_the_latest_version_of_one_STARNET_holon_is_kept()
        {
            var id = Guid.NewGuid();
            var result = OAPPManager.FilterResultsForVersion(IdName, Guid.Empty,
                Loaded(Holon(id, "1.0.0", true), Holon(id, "1.0.2", true), Holon(id, "1.0.1", true)));

            result.Result.Single().STARNETDNA.Version.Should().Be("1.0.2");
        }
    }
}
