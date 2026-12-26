using System;
using System.Collections.Generic;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>The "StarnetPublished" metadata key the anonymous STARNET list reads: written whenever a record's DNA is written.</summary>
    public class STARNETPublishedKeyTests
    {
        [Fact]
        public void The_key_name_is_the_one_the_backfill_script_writes()
            => OAPPManager.PublishedMetaDataKey.Should().Be("StarnetPublished");

        [Theory]
        [InlineData(true, "1")]
        [InlineData(false, "0")]
        public void Setting_the_DNA_stamps_the_published_key(bool published, string expected)
        {
            var holon = new STARNETHolon { STARNETDNA = new STARNETDNA { PublishedOnSTARNET = published } };
            holon.MetaData["StarnetPublished"].Should().Be(expected);
        }

        [Fact]
        public void Stamping_follows_a_change_to_the_DNA_and_creates_missing_metadata()
        {
            var holon = new OAPP { STARNETDNA = new STARNETDNA { PublishedOnSTARNET = false } };
            holon.STARNETDNA.PublishedOnSTARNET = true;
            holon.MetaData = null;

            OAPPManager.StampPublished(holon);

            holon.MetaData["StarnetPublished"].Should().Be("1");
        }
    }
}
