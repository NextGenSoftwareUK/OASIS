// Shrinks an OASIS_DNA.json by dropping values that equal the typed C# defaults, for hosts that keep it in a size-limited
// environment variable (Railway: 32,768 characters). Usage: OasisDnaTrim < OASIS_DNA.json > trimmed.json
// Sizes go to stderr. Nothing is written unless the trimmed JSON loads to exactly the same settings as the input.
using NextGenSoftware.OASIS.API.DNA;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

var input = Console.In.ReadToEnd();
var original = JObject.Parse(input);
var defaults = JObject.Parse(JsonConvert.SerializeObject(new OASISDNA()));
var trimmed = (JObject)original.DeepClone();
Trim(trimmed, defaults);

// The same loader the host uses. Compared in full, so a value that does not default the way it looks fails here.
static JToken Loaded(string json) => JToken.Parse(JsonConvert.SerializeObject(JsonConvert.DeserializeObject<OASISDNA>(json)));
var output = trimmed.ToString(Formatting.None);
if (!JToken.DeepEquals(Loaded(input), Loaded(output)))
{
    Console.Error.WriteLine("The trimmed DNA does not load to the same settings; nothing was written. Differences at:");
    foreach (var path in Differences(Loaded(input), Loaded(output)).Take(15)) Console.Error.WriteLine("  " + path);
    return 1;
}
Console.Error.WriteLine($"input {input.Length} characters, minified {original.ToString(Formatting.None).Length}, trimmed {output.Length}");
Console.Out.Write(output);
return 0;

// Paths only: values may be secrets.
static IEnumerable<string> Differences(JToken left, JToken right)
{
    if (JToken.DeepEquals(left, right)) yield break;
    if (left is JObject a && right is JObject b)
    {
        foreach (var name in a.Properties().Select(p => p.Name).Union(b.Properties().Select(p => p.Name)))
            foreach (var path in Differences(a[name] ?? JValue.CreateNull(), b[name] ?? JValue.CreateNull()))
                yield return path;
        yield break;
    }
    yield return left.Path.Length > 0 ? left.Path : right.Path;
}

// Removes a property only where the file and the defaults agree. Sections the C# classes do not know are kept as they are,
// because other readers of the raw file may use them.
static void Trim(JObject value, JObject standard)
{
    foreach (var property in value.Properties().ToList())
    {
        if (!standard.TryGetValue(property.Name, StringComparison.Ordinal, out var expected)) continue;
        if (property.Value is JObject child && expected is JObject expectedChild)
        {
            Trim(child, expectedChild);
            if (!child.HasValues) property.Remove();
        }
        else if (JToken.DeepEquals(property.Value, expected)) property.Remove();
    }
}
