using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.LensOASIS.UnitTests
{
    /// <summary>Shapes taken from live api.lens.xyz responses (Lens v3 Account and Post).</summary>
    [TestClass]
    public class LensV3MappingTests
    {
        [DataTestMethod]
        [DataRow("geo:51.5074,-0.1278", 51.5074, -0.1278)]
        [DataRow("geo:-33.8688,151.2093,40;u=10", -33.8688, 151.2093)]
        public void ParsesGeoUri(string uri, double lat, double lng)
        {
            Assert.IsTrue(LensOASIS.TryParseGeoUri(uri, out var a, out var b));
            Assert.AreEqual(lat, a, 1e-9); Assert.AreEqual(lng, b, 1e-9);
        }

        [DataTestMethod]
        [DataRow(null)] [DataRow("")] [DataRow("51.5,-0.1")] [DataRow("geo:95,0")] [DataRow("geo:abc")]
        public void RejectsInvalidGeoUri(string uri) => Assert.IsFalse(LensOASIS.TryParseGeoUri(uri, out _, out _));

        [TestMethod]
        public void MapsCheckInPostWithPosition()
        {
            using var doc = JsonDocument.Parse("""
            { "id": "1101", "timestamp": "2026-12-05T06:26:19+00:00",
              "author": { "address": "0x0De6", "username": { "value": "lens/someone" } },
              "metadata": { "__typename": "CheckingInMetadata", "content": "Here", "position": "geo:51.5080,-0.1280", "location": "Trafalgar Square" },
              "stats": { "reactions": 3, "comments": 1, "reposts": 0 } }
            """);
            var h = LensOASIS.MapPublicationToHolon(doc.RootElement);
            Assert.AreEqual("1101", h.ProviderUniqueStorageKey[ProviderType.LensOASIS]);
            Assert.AreEqual(51.5080, (double)h.MetaData["Latitude"], 1e-9);
            Assert.AreEqual("lens/someone", h.MetaData["AuthorHandle"]);
            Assert.AreEqual(3L, h.MetaData["Reactions"]);
            Assert.AreEqual("Trafalgar Square", h.MetaData["Location"]);
        }

        [TestMethod]
        public void MapsAccount()
        {
            using var doc = JsonDocument.Parse("""
            { "address": "0xAd2c", "owner": "0x7241", "username": { "value": "lens/stani", "localName": "stani" },
              "metadata": { "name": "Stani", "bio": "Founder", "picture": "https://example.invalid/p.webp" } }
            """);
            var a = LensOASIS.MapProfileToAvatar(doc.RootElement);
            Assert.AreEqual("0xAd2c", a.ProviderUniqueStorageKey[ProviderType.LensOASIS]);
            Assert.AreEqual("stani", a.Username);
            Assert.AreEqual("Stani", a.FirstName);
            Assert.AreEqual("0x7241", a.MetaData["OwnerAddress"]);
        }
    }
}
