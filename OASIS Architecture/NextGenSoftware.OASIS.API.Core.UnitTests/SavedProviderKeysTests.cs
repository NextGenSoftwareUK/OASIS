using System.Collections.Generic;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Helpers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class SavedProviderKeysTests
    {
        [Fact]
        public void ADictionaryWithoutSavedKeysIsItself()
        {
            var values = new Dictionary<string, object> { ["colour"] = "blue" };

            SavedProviderKeys.Without(values).Should().BeSameAs(values);
            SavedProviderKeys.Without((object)null).Should().BeNull();
            SavedProviderKeys.Without((object)7).Should().Be(7);
        }

        [Fact]
        public void SavedKeysAreLeftOutOfACopy()
        {
            var values = new Dictionary<string, object> { ["web6_apikey_openai"] = "stored-value", ["WEB6_APIKEY_X"] = "stored-value", ["colour"] = "blue" };

            SavedProviderKeys.Without(values).Should().ContainSingle().Which.Key.Should().Be("colour");
            values.Should().HaveCount(3);
        }

        [Fact]
        public void SavedKeysAreRemovedAtAnyDepthOfAJsonDocument()
        {
            const string json = "{\"result\":[{\"metaData\":{\"web6_apikey_openai\":\"stored-value\",\"colour\":\"blue\"}}]}";

            SavedProviderKeys.RemoveFromJson(json).Should().Be("{\"result\":[{\"metaData\":{\"colour\":\"blue\"}}]}");
            SavedProviderKeys.RemoveFromJson("web6_apikey_ is a prefix").Should().Be("web6_apikey_ is a prefix");
            SavedProviderKeys.RemoveFromJson(null).Should().BeNull();
        }
    }
}
