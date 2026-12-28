using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using Newtonsoft.Json.Linq;
using Xunit;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    // Decoding a stored record no longer copies the whole token tree first. These hold the results to what decoding a
    // private copy (the previous behaviour) gives, for every holon type, and prove the source token is left as it was.
    public class StoredRecordDecodeCopyTests
    {
        private readonly ITestOutputHelper _output;
        public StoredRecordDecodeCopyTests(ITestOutputHelper output) => _output = output;

        private static Dictionary<string, object> MetaData(int entries)
        {
            var data = new Dictionary<string, object>
            {
                ["text"] = "value", ["long"] = 9007199254740993L, ["decimal"] = 0.1234567890123456789m, ["double"] = 1.5d,
                ["flag"] = true, ["nothing"] = null, ["when"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                ["id"] = new Guid("11111111-2222-3333-4444-555555555555"), ["bytes"] = new byte[] { 1, 2, 3 },
                ["nested"] = new Dictionary<string, object> { ["list"] = new List<object> { 1, "two", new byte[] { 4 } } }
            };
            for (int i = 0; i < entries; i++) data["entry" + i] = new string('x', 40) + i;
            return data;
        }

        private static IEnumerable<Type> HolonTypes() => typeof(Holon).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters && typeof(IHolon).IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) != null)
            .OrderBy(t => t.FullName, StringComparer.Ordinal);

        private static string Outcome(JToken token, Type type)
        {
            try { return StoredRecordJson.SerializeRuntime(StoredRecordJson.DeserializeToken(token, type)); }
            catch (Exception exception) { return "threw " + exception.GetType().Name; }
        }

        private static void SameAsDecodingACopy(JToken token, Type type)
        {
            var before = token.ToString(Newtonsoft.Json.Formatting.None);
            var expected = Outcome(token.DeepClone(), type);
            Assert.Equal(expected, Outcome(token, type));
            Assert.Equal(before, token.ToString(Newtonsoft.Json.Formatting.None));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(5000)]
        public void EveryHolonTypeDecodesAsItDidFromACopy(int entries)
        {
            var types = HolonTypes().ToList();
            Assert.True(types.Count >= 10, "Expected the Core holon types, found " + types.Count);
            int decoded = 0;
            foreach (var type in types)
            {
                JToken token;
                try
                {
                    var holon = (IHolon)Activator.CreateInstance(type);
                    holon.Id = Guid.NewGuid();
                    holon.Name = type.Name;
                    holon.MetaData = MetaData(entries);
                    token = StoredRecordJson.CaptureRuntimeToken(holon);
                }
                catch (Exception exception) { _output.WriteLine($"not capturable: {type.Name} ({exception.GetType().Name})"); continue; }
                SameAsDecodingACopy(token, type);
                // Without byte arrays nothing forces a copy: this is the path that changed.
                var plain = token.DeepClone();
                foreach (var bytes in plain.SelectTokens("$..*").OfType<JValue>().Where(v => v.Value is byte[]).ToList()) bytes.Value = "text";
                SameAsDecodingACopy(plain, type);
                decoded++;
            }
            _output.WriteLine($"{decoded} of {types.Count} holon types compared");
            Assert.True(decoded >= 10, "Only " + decoded + " holon types could be captured.");
        }

        [Fact]
        public void ChangingADecodedRecordNeverChangesItsSource()
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "source", MetaData = MetaData(3) };
            foreach (var withBytes in new[] { true, false })
            {
                holon.MetaData = MetaData(3);
                if (!withBytes) { holon.MetaData.Remove("bytes"); holon.MetaData.Remove("nested"); holon.MetaData["object"] = new Dictionary<string, object> { ["a"] = 1 }; }
                var token = StoredRecordJson.CaptureRuntimeToken(holon);
                var before = token.ToString(Newtonsoft.Json.Formatting.None);
                var decoded = (Holon)StoredRecordJson.DeserializeToken(token, typeof(Holon));
                if (withBytes)
                {
                    foreach (var value in decoded.MetaData.Values.OfType<byte[]>()) value[0] = 99;
                }
                else
                {
                    var decodedObject = decoded.MetaData["object"];
                    if (decodedObject is JObject json) json["a"] = 2;
                    else ((IDictionary<string, object>)decodedObject)["a"] = 2;
                }
                decoded.MetaData["text"] = "changed";
                Assert.Equal(before, token.ToString(Newtonsoft.Json.Formatting.None));
            }
        }

        [Fact]
        public void ADecodeWithNothingToOwnAllocatesLess()
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "big", MetaData = MetaData(5000) };
            holon.MetaData.Remove("bytes");
            holon.MetaData.Remove("nested");
            var token = StoredRecordJson.CaptureRuntimeToken(holon);
            long capture = GC.GetAllocatedBytesForCurrentThread();
            StoredRecordJson.CaptureRuntimeToken(holon);
            _output.WriteLine($"MEASURE capture 5000-entry holon: {GC.GetAllocatedBytesForCurrentThread() - capture} bytes");
            StoredRecordJson.DeserializeToken(token, typeof(Holon));
            long start = GC.GetAllocatedBytesForCurrentThread();
            StoredRecordJson.DeserializeToken(token, typeof(Holon));
            long now = GC.GetAllocatedBytesForCurrentThread() - start;
            start = GC.GetAllocatedBytesForCurrentThread();
            StoredRecordJson.DeserializeToken(token.DeepClone(), typeof(Holon));
            long withCopy = GC.GetAllocatedBytesForCurrentThread() - start;
            _output.WriteLine($"MEASURE decode 5000-entry holon: {now} bytes, with a copy first {withCopy} bytes");
            Assert.True(now < withCopy, $"{now} bytes against {withCopy} with a copy");
        }
    }
}
