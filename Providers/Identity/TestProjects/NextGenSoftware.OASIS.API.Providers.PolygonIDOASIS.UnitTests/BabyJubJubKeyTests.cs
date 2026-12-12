using System;
using System.Numerics;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.UnitTests;

/// <summary>Vectors produced by circomlibjs 0.1.7 (eddsa.prv2pub, babyjub.packPoint) and blake-hash 2.0.0 (blake512).</summary>
[TestClass]
public class BabyJubJubKeyTests
{
    [DataTestMethod]
    [DataRow("", "a8cfbbd73726062df0c6864dda65defe58ef0cc52a5625090fa17601e1eecd1b628e94f396ae402a00acc9eab77b4d4c2e852aaaa25a636d80af3fc7913ef5b8")]
    [DataRow("a*120", "7d199c5190bbc1d60955a2de34e969dc88e43b7961998855bde5dd0a9300bc47ac398fd30f3fe939f4ba27a7eb21544d53f4b8b784be1c6b5d3ca337a25411ac")]
    [DataRow("a*200", "42d41e8a59a5ff596800c62d3f3aa1d002d0d561783ec8403db2c3665fd167e30c0a73eded9032de333e1ba07784abfeb58857878cfa6110744c96ee8b2e4315")]
    public void Blake512MatchesReference(string input, string expected)
    {
        byte[] data = input == "" ? Array.Empty<byte>() : Encoding.ASCII.GetBytes(new string('a', int.Parse(input[2..])));
        Assert.AreEqual(expected, Convert.ToHexString(Blake512.Hash(data)).ToLowerInvariant());
    }

    [DataTestMethod]
    [DataRow("0001020304050607080900010203040506070809000102030405060708090001",
        "13277427435165878497778222415993513565335242147425444199013288855685581939618",
        "13622229784656158136036771217484571176836296686641868549125388198837476602820",
        "c433f7a696b7aa3a5224efb3993baf0ccd9e92eecee0c29a3f6c8208a9e81d9e")]
    [DataRow("ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff",
        "17788520011381179593941793542177088003738527034733847264387142974438571928495",
        "13178053446645437930489469951744660170316110624006459804440531388532406836835",
        "635e3305cab688db4c4ab29d405ef1a511dc8d6812080ecb9b7bddfb9083229d")]
    public void PublicKeyMatchesCircomlibjs(string prv, string x, string y, string packed)
    {
        var pub = BabyJubJub.PublicKey(Convert.FromHexString(prv));
        Assert.AreEqual(BigInteger.Parse(x), pub.X);
        Assert.AreEqual(BigInteger.Parse(y), pub.Y);
        Assert.IsTrue(BabyJubJub.OnCurve(pub));
        Assert.AreEqual(packed, Convert.ToHexString(BabyJubJub.Compress(pub)).ToLowerInvariant());
    }

    [TestMethod]
    public void ProviderGeneratesConsistentKeyPair()
    {
        var r = new PolygonIDOASIS().GenerateKeyPair();
        Assert.IsFalse(r.IsError, r.Message);
        var pub = BabyJubJub.PublicKey(Convert.FromHexString(r.Result.PrivateKey));
        Assert.AreEqual(Convert.ToHexString(BabyJubJub.Compress(pub)).ToLowerInvariant(), r.Result.PublicKey);
        Assert.AreEqual(pub.X + "," + pub.Y, r.Result.WalletAddressLegacy);
        Assert.AreNotEqual(r.Result.PrivateKey, new PolygonIDOASIS().GenerateKeyPairAsync().Result.Result.PrivateKey);
    }
}
