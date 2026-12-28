using System;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Binds an operation receipt to the delivery enrollment as well as to the write itself,
/// so one operation id cannot be replayed with other targets.</summary>
public static class HolonReplicationFingerprint
{
    public static string Create(string mutationFingerprint, HolonReplicationEnrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(mutationFingerprint);
        ArgumentNullException.ThrowIfNull(enrollment);
        var intent = new JObject { ["format"] = 1, ["kind"] = "atomic-holon-replication",
            ["mutation"] = mutationFingerprint, ["source"] = enrollment.SourceId, ["targets"] = new JArray(enrollment.TargetIds) };
        if (enrollment.SourceStorageIdentity != null)
        {
            intent["format"] = 2;
            intent["sourceStorageBinding"] = enrollment.SourceStorageIdentity.BindingFingerprint;
        }
        if (enrollment.NativeRoutes.Count > 0)
        {
            intent["format"] = 3;
            intent["routes"] = JObject.Parse(HolonReplicationRouteDescriptors.Capture(enrollment.NativeRoutes));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(intent.ToString(Formatting.None))));
    }
}
