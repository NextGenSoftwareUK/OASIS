using System.Collections.Generic;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class ExternalLinksTests
    {
        [Theory]
        [InlineData("https://example.com")]
        [InlineData("HTTP://Example.com:8080/a/b?c=d&e=%20#f")]
        [InlineData("https://[::1]:443/x")]
        public void Web_addresses_are_accepted(string url) => Assert.True(ExternalLinks.IsSafe(url));

        [Theory]
        [InlineData("example.com")]
        [InlineData("file:///etc/passwd")]
        [InlineData("javascript:alert(1)")]
        [InlineData("steam://run/1")]
        [InlineData("-a Calculator")]
        [InlineData("\\\\server\\share\\x.exe")]
        [InlineData("https://")]
        [InlineData("https://user@example.com/")]
        [InlineData("https://example.com/\" & calc & \"")]
        [InlineData("https://example.com/'; rm -rf x; '")]
        [InlineData("https://example.com/`id`")]
        [InlineData("https://example.com/|calc")]
        [InlineData("https://example.com/\ncalc")]
        public void Other_links_are_refused(string url) => Assert.False(ExternalLinks.IsSafe(url));

        [Fact]
        public void A_quest_with_a_refused_link_is_named_and_an_empty_link_is_not()
        {
            var cue = new CrossGameEvent { WebsiteUrl = "file:///etc/passwd" };
            var quest = new Quest { Objectives = new List<Objective> { new Objective { CrossGameEventsOnComplete = new List<CrossGameEvent> { cue } } } };

            Assert.StartsWith("WebsiteUrl", ExternalLinks.Refusal(quest));

            cue.WebsiteUrl = "";
            Assert.Null(ExternalLinks.Refusal(quest));
        }

        [Fact]
        public void A_hotspot_link_is_checked() =>
            Assert.StartsWith("VideoUrl", ExternalLinks.Refusal(new GeoHotSpot { VideoUrl = "smb://host/share" }));
    }
}
