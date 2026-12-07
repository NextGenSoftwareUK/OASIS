using System.Text;
using Ipfs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IpfsCore.UnitTests;

/// <summary>Published IPFS vectors for "hello world": any change here changes the identity of stored content.</summary>
[TestClass]
public class ContentAddressingTests
{
    private static readonly byte[] Hello = Encoding.UTF8.GetBytes("hello world");

    [TestMethod]
    public void Sha256_multihash_matches_the_published_base58() =>
        Assert.AreEqual("QmaozNR7DZHQK1ZcU9p7QdrshMvXqWK6gpu5rmrkPdT3L4", MultiHash.ComputeHash(Hello).ToBase58());

    [TestMethod]
    public void Raw_cid_version_1_matches_the_published_base32()
    {
        var cid = new Cid { Version = 1, ContentType = "raw", Encoding = "base32", Hash = MultiHash.ComputeHash(Hello) };

        Assert.AreEqual("bafkreifzjut3te2nhyekklss27nh3k72ysco7y32koao5eei66wof36n5e", cid.Encode());
        Assert.AreEqual(cid, Cid.Decode(cid.Encode()));
    }

    [TestMethod]
    public void A_multihash_matches_only_its_own_content()
    {
        var hash = MultiHash.ComputeHash(Hello);

        Assert.IsTrue(hash.Matches(Hello));
        Assert.IsFalse(hash.Matches(Encoding.UTF8.GetBytes("hello worlds")));
    }

    [TestMethod]
    public void Base58_round_trips_leading_zeroes()
    {
        var bytes = new byte[] { 0, 0, 1, 2, 255 };

        CollectionAssert.AreEqual(bytes, Base58.Decode(Base58.Encode(bytes)));
    }
}
