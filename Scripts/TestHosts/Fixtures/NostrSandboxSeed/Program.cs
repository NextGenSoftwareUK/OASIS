using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using NextGenSoftware.OASIS.API.Providers.NostrOASIS;

if (args is not ["wss://nostr-owned:8443/"])
    throw new ArgumentException("The owned TLS Nostr relay is required.");

using var publisher = new NostrOASIS(args, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant());
var ids = new List<string>(3);
for (var index = 1; index <= 3; index++)
{
    var result = await publisher.PublishNoteAsync("Owned WEB4 CQL routing note " + index);
    if (result.IsError || result.Result is not { } signedId || !Regex.IsMatch(signedId, @"\A[0-9a-f]{64}\z"))
        throw new InvalidOperationException("The real relay did not acknowledge the signed note.");
    ids.Add(signedId);
}
if (ids.Distinct(StringComparer.Ordinal).Count() != 3)
    throw new InvalidOperationException("The owned relay did not acknowledge three unique events.");

Console.WriteLine(JsonSerializer.Serialize(ids));
