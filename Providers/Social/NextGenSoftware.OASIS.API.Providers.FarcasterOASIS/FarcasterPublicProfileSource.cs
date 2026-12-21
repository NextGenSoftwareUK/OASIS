using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS;

/// <summary>Public Farcaster profile data from the keyless Snapchain HTTP API, one record per FID.</summary>
public sealed class FarcasterPublicProfileSource : PublicRecordQuerySource
{
    public FarcasterPublicProfileSource(Guid sourceOwner, IEnumerable<string> fids, HttpMessageHandler handler = null)
        : base(PType.FarcasterOASIS, sourceOwner, "farcaster-profiles", fids, handler) { }

    protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string fid, CancellationToken cancellationToken)
    {
        if (!ulong.TryParse(fid, out var number) || number == 0) throw new ArgumentException("A positive FID is required.");
        using var document = await SendJsonAsync(new HttpRequestMessage(HttpMethod.Get,
            "https://snap.farcaster.xyz:3381/v1/userDataByFid?fid=" + number), cancellationToken);
        var fields = new Dictionary<string, object> { ["FarcasterFid"] = fid };
        foreach (var message in document.RootElement.GetProperty("messages").EnumerateArray())
        {
            var data = message.GetProperty("data");
            if (data.GetProperty("fid").GetUInt64() != number) throw new InvalidDataException("Snapchain returned another FID.");
            if (!data.TryGetProperty("userDataBody", out var body)) continue;
            var value = body.GetProperty("value").GetString();
            switch (body.GetProperty("type").GetString())
            {
                case "USER_DATA_TYPE_DISPLAY": fields["name"] = value; break;
                case "USER_DATA_TYPE_BIO": fields["description"] = value; break;
                case "USER_DATA_TYPE_USERNAME": fields["FarcasterUsername"] = value; break;
            }
        }
        if (fields.Count == 1) throw new InvalidDataException("Snapchain has no profile data for this FID.");
        return fields;
    }
}
