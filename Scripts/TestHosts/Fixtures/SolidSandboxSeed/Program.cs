using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SOLIDOASIS;

if (Environment.GetEnvironmentVariable("OASIS_SOLID_SEED_SCOPE") != "owned-runner")
    throw new InvalidOperationException("This fixture only prepares the isolated runner source.");

var key = Convert.FromBase64String(Environment.GetEnvironmentVariable("OASIS_SOLID_STORAGE_KEY")
    ?? throw new InvalidOperationException("An isolated record key is required."));
const string root = "http://localhost:13000/";
using var codec = new SolidPrivateRecordCodec(new Uri(root), key);
var owner = Guid.NewGuid();
var records = Enumerable.Range(1, 3).Select(number =>
{
    var row = new Holon
    {
        Id = Guid.NewGuid(),
        Name = $"Owned SOLID record {number}",
        CreatedByAvatarId = owner,
        IsPublic = true,
        IsNewHolon = true
    };
    var turtle = codec.Encode<IHolon>(row);
    var decoded = codec.Decode<IHolon>(turtle, row.Id);
    if (decoded.Id != row.Id || decoded.CreatedByAvatarId != owner || !decoded.IsPublic)
        throw new InvalidOperationException("The packaged SOLID codec did not recover its exact public fixture record.");
    var bytes = Encoding.UTF8.GetBytes(turtle);
    return new
    {
        id = row.Id,
        sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
        turtleBase64 = Convert.ToBase64String(bytes)
    };
}).ToArray();
Console.WriteLine("OASIS_SOLID_SEED=" + JsonSerializer.Serialize(new { schema = 1, root, records }));
