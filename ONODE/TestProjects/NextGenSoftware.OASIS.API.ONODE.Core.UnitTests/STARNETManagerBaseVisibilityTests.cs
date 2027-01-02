using System;
using System.IO;
using System.Collections.Generic;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Enums;
using RuntimeRecord = NextGenSoftware.OASIS.API.ONODE.Core.Holons.Runtime;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;
using FluentAssertions;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    public class STARNETManagerBaseVisibilityTests
    {
        private static readonly Guid Owner = Guid.NewGuid();
        private static readonly Guid Other = Guid.NewGuid();

        [Fact]
        public void Only_a_successful_empty_runtime_catalogue_can_consult_the_active_index()
        {
            var rows = new OASISResult<IEnumerable<RuntimeRecord>>(Array.Empty<RuntimeRecord>());
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, rows).Should().BeTrue();
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, false, rows).Should().BeFalse();
            RuntimeManager.NeedsRuntimeIndex(HolonType.All, true, rows).Should().BeFalse();
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, null).Should().BeFalse();
            rows.IsError = true;
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, rows).Should().BeFalse();
            rows.IsError = false;
            rows.Exception = new InvalidOperationException();
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, rows).Should().BeFalse();
            rows.Exception = null;
            rows.Result = null;
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, rows).Should().BeFalse();
            rows.Result = new[] { new RuntimeRecord() };
            RuntimeManager.NeedsRuntimeIndex(HolonType.Runtime, true, rows).Should().BeFalse();
        }

        [Fact]
        public void First_publication_replaces_the_draft_index_without_changing_the_series()
        {
            var metadata = new System.Collections.Generic.Dictionary<string, object>
            {
                ["Version"] = "1.0.0", ["VersionSequence"] = 1, ["STARNETHolonId"] = "series"
            };
            RuntimeManager.IndexPublishedRelease(metadata, "1.1.0", 2);
            metadata["Version"].Should().Be("1.1.0");
            metadata["STARNETHolonId"].Should().Be("series");
            RuntimeManager.MatchesReleaseSequence(2, 2, metadata["VersionSequence"]).Should().BeTrue();
            RuntimeManager.MatchesReleaseSequence(1, 2, metadata["VersionSequence"]).Should().BeFalse();
        }

        [Theory]
        [InlineData(2, 2, null, true)]
        [InlineData(2, 0, "2", true)]
        [InlineData(2, 2, "2", true)]
        [InlineData(2, 1, "2", false)]
        [InlineData(2, 2, "1", false)]
        [InlineData(2, 0, null, false)]
        [InlineData(2, 3, null, false)]
        [InlineData(0, 0, null, false)]
        public void Exact_release_requires_one_consistent_sequence(int requested, int dna, string index, bool expected)
        {
            RuntimeManager.MatchesReleaseSequence(requested, dna, index).Should().Be(expected);
        }

        [Theory]
        [InlineData("IPFSOASIS", "owned", true)]
        [InlineData("IPFSOASIS", " ", false)]
        [InlineData("IPFSOASIS", null, false)]
        [InlineData("All", "owned", false)]
        [InlineData("Default", "owned", false)]
        [InlineData("None", "owned", false)]
        [InlineData("MongoDBOASIS", "owned", false)]
        public void Package_recovery_requires_a_matching_provider_key(string providerName, string key, bool expected)
        {
            var dna = new Mock<ISTARNETDNA>();
            dna.SetupGet(x => x.PublishedProviderType).Returns(providerName);
            var release = new Mock<ISTARNETHolon>();
            release.SetupGet(x => x.STARNETDNA).Returns(dna.Object);
            var keys = new Dictionary<ProviderType, string>();
            if (key != null) keys[ProviderType.IPFSOASIS] = key;
            release.SetupGet(x => x.ProviderUniqueStorageKey).Returns(keys);
            RuntimeManager.TryPackageBinding(release.Object, out _, out _).Should().Be(expected);
        }

        [Fact]
        public void Binary_upload_requires_the_exact_series_version_and_release_index()
        {
            var original = new Mock<ISTARNETDNA>();
            original.SetupGet(x => x.Id).Returns(Owner);
            original.SetupGet(x => x.Version).Returns("2.3.4");
            original.SetupGet(x => x.VersionSequence).Returns(1);
            var target = new Mock<ISTARNETDNA>();
            target.SetupGet(x => x.Id).Returns(Owner);
            target.SetupGet(x => x.Version).Returns("2.3.4");
            target.SetupGet(x => x.VersionSequence).Returns(1);
            bool Matches() => RuntimeManager.MatchesPackageRelease(original.Object, target.Object);
            Matches().Should().BeTrue();
            target.SetupGet(x => x.Id).Returns(Other);
            Matches().Should().BeFalse();
            target.SetupGet(x => x.Id).Returns(Owner);
            target.SetupGet(x => x.Version).Returns("2.3.5");
            Matches().Should().BeFalse();
            target.SetupGet(x => x.Version).Returns("2.3.4");
            target.SetupGet(x => x.VersionSequence).Returns(2);
            Matches().Should().BeFalse();
            original.SetupGet(x => x.VersionSequence).Returns(0);
            target.SetupGet(x => x.VersionSequence).Returns(0);
            Matches().Should().BeFalse();
        }

        private static ISTARNETHolon Holon(bool? publishedOnSTARNET, Guid creator, DateTime publishedOn)
        {
            var holon = new Mock<ISTARNETHolon>();

            if (publishedOnSTARNET == null)
            {
                holon.SetupGet(h => h.STARNETDNA).Returns((ISTARNETDNA)null);
                return holon.Object;
            }

            var dna = new Mock<ISTARNETDNA>();
            dna.SetupGet(d => d.PublishedOnSTARNET).Returns(publishedOnSTARNET.Value);
            dna.SetupGet(d => d.CreatedByAvatarId).Returns(creator);
            dna.SetupGet(d => d.PublishedOn).Returns(publishedOn);
            holon.SetupGet(h => h.STARNETDNA).Returns(dna.Object);
            return holon.Object;
        }

        [Fact]
        public void Anonymous_sees_only_holons_published_on_STARNET()
        {
            OAPPManager.IsVisibleToAvatar(Holon(true, Owner, DateTime.UtcNow), Guid.Empty).Should().BeTrue();
            OAPPManager.IsVisibleToAvatar(Holon(false, Owner, DateTime.UtcNow), Guid.Empty).Should().BeFalse();
            OAPPManager.IsVisibleToAvatar(Holon(true, Owner, DateTime.MinValue), Guid.Empty).Should().BeFalse();
            OAPPManager.IsVisibleToAvatar(Holon(false, Owner, DateTime.MinValue), Guid.Empty).Should().BeFalse();
        }

        [Fact]
        public void Anonymous_never_sees_holons_without_STARNETDNA_or_null()
        {
            OAPPManager.IsVisibleToAvatar(Holon(null, Owner, DateTime.MinValue), Guid.Empty).Should().BeFalse();
            OAPPManager.IsVisibleToAvatar(null, Guid.Empty).Should().BeFalse();
        }

        [Fact]
        public void Only_the_creator_sees_a_holon_without_STARNETDNA()
        {
            var holon = new Mock<ISTARNETHolon>();
            holon.SetupGet(h => h.STARNETDNA).Returns((ISTARNETDNA)null);
            holon.SetupGet(h => h.CreatedByAvatarId).Returns(Owner);

            OAPPManager.IsVisibleToAvatar(holon.Object, Owner).Should().BeTrue();
            OAPPManager.IsVisibleToAvatar(holon.Object, Other).Should().BeFalse();
        }

        [Fact]
        public void Deleted_releases_remain_hidden_even_with_a_publication_receipt()
        {
            var record = Holon(true, Owner, DateTime.UtcNow);
            Mock.Get(record).SetupGet(h => h.DeletedDate).Returns(DateTime.UtcNow);
            foreach (var viewer in new[] { Guid.Empty, Owner, Other })
                RuntimeManager.IsVisibleToAvatar(record, viewer).Should().BeFalse();
        }

        [Fact]
        public void Missing_DNA_requires_a_known_matching_creator()
        {
            var record = Holon(null, Owner, DateTime.MinValue);
            RuntimeManager.IsVisibleToAvatar(record, Guid.Empty).Should().BeFalse();
            RuntimeManager.IsVisibleToAvatar(record, Other).Should().BeFalse();
            Mock.Get(record).SetupGet(h => h.CreatedByAvatarId).Returns(Owner);
            RuntimeManager.IsVisibleToAvatar(record, Owner).Should().BeTrue();
            RuntimeManager.IsVisibleToAvatar(record, Other).Should().BeFalse();
            RuntimeManager.IsVisibleToAvatar(record, Guid.Empty).Should().BeFalse();
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void Partial_publication_is_visible_only_to_its_creator(bool registered, bool dated)
        {
            var record = Holon(registered, Owner, dated ? DateTime.UtcNow : DateTime.MinValue);
            RuntimeManager.IsVisibleToAvatar(record, Owner).Should().BeTrue();
            RuntimeManager.IsVisibleToAvatar(record, Other).Should().BeFalse();
            RuntimeManager.IsVisibleToAvatar(record, Guid.Empty).Should().BeFalse();
        }

        [Fact]
        public void Legacy_draft_follows_the_same_owner_rule_as_the_owner_catalogue()
        {
            var legacy = Holon(false, Guid.Empty, DateTime.MinValue);
            Mock.Get(legacy).SetupGet(h => h.CreatedByAvatarId).Returns(Owner);
            RuntimeManager.IsVisibleToAvatar(legacy, Owner).Should().BeTrue();
            RuntimeManager.IsVisibleToAvatar(legacy, Other).Should().BeFalse();
            RuntimeManager.IsVisibleToAvatar(legacy, Guid.Empty).Should().BeFalse();

            var assigned = Holon(false, Other, DateTime.MinValue);
            Mock.Get(assigned).SetupGet(h => h.CreatedByAvatarId).Returns(Owner);
            RuntimeManager.IsVisibleToAvatar(assigned, Owner).Should().BeFalse();
            RuntimeManager.IsVisibleToAvatar(assigned, Other).Should().BeTrue();
        }

        [Fact]
        public void Owner_sees_own_drafts()
        {
            OAPPManager.IsVisibleToAvatar(Holon(false, Owner, DateTime.MinValue), Owner).Should().BeTrue();
        }

        [Fact]
        public void Other_avatars_do_not_see_unpublished_drafts_but_see_published()
        {
            OAPPManager.IsVisibleToAvatar(Holon(false, Owner, DateTime.MinValue), Other).Should().BeFalse();
            OAPPManager.IsVisibleToAvatar(Holon(true, Owner, DateTime.UtcNow), Other).Should().BeTrue();
        }
    }
}
