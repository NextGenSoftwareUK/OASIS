using System;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests
{
    // Stored receipts carry this digest, so hashing while writing must give what hashing a serialised copy gave.
    [TestClass]
    public class ReceiptDigestStreamingTests
    {
        private static string FromACopy(JObject document)
        {
            var body = new JObject { ["format"] = document["format"]?.DeepClone(), ["operation"] = document["operation"]?.DeepClone(), ["intent"] = document["intent"]?.DeepClone(), ["roots"] = document["roots"]?.DeepClone(), ["nodes"] = document["nodes"]?.DeepClone() };
            if (document.Value<int>("format") == 4) body["delta"] = document["delta"]?.DeepClone();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body.ToString(Formatting.None))));
        }

        private static string Current(JObject document)
        {
            var type = typeof(HolonGraphWritePlan).Assembly.GetType("NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ConditionalHolonReceipt", true)!;
            return (string)type.GetMethod("Digest", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { document })!;
        }

        [DataTestMethod]
        [DataRow(3, 0)]
        [DataRow(4, 0)]
        [DataRow(4, 1)]
        [DataRow(4, 3000)]
        public void TheStreamedDigestIsTheDigestOfTheSerialisedCopy(int format, int nodes)
        {
            var list = new JArray();
            for (int i = 0; i < nodes; i++)
                list.Add(new JObject
                {
                    ["id"] = Guid.NewGuid().ToString(), ["text"] = "\u00e9\u4e2d\ud83d\ude00 \"quoted\" \\ \n \u2028" + new string('x', i % 90),
                    ["lone"] = "\ud800", ["long"] = long.MaxValue, ["decimal"] = 0.1234567890123456789m, ["double"] = 1.5e300,
                    ["raw"] = new JRaw("123456789012345678901234567890"), ["null"] = null, ["flag"] = i % 2 == 0,
                    ["when"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), ["bytes"] = new byte[] { 1, 2, 3 }, ["empty"] = new JObject()
                });
            var document = new JObject { ["format"] = format, ["operation"] = Guid.NewGuid().ToString(), ["roots"] = new JArray(Guid.NewGuid().ToString()), ["nodes"] = list, ["delta"] = "{\"a\":1}", ["digest"] = "ignored" };
            FromACopy(document); Current(document);
            long start = GC.GetAllocatedBytesForCurrentThread();
            FromACopy(document);
            long before = GC.GetAllocatedBytesForCurrentThread() - start;
            start = GC.GetAllocatedBytesForCurrentThread();
            Current(document);
            Console.WriteLine($"MEASURE receipt digest {nodes} nodes: {before} bytes before, {GC.GetAllocatedBytesForCurrentThread() - start} now");
            // "intent" is left out: a missing member is hashed as null.
            Assert.AreEqual(FromACopy(document), Current(document));
            document["intent"] = "fingerprint";
            Assert.AreEqual(FromACopy(document), Current(document));
        }
    }
}
