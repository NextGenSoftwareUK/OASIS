using System.Linq;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.OASISBootLoader
{
    public static partial class OASISBootLoader
    {
        /// <summary>
        /// Checks that a chain provider's DNA block names the network it connects to. No network is ever assumed: a
        /// provider whose block is absent or leaves one of these settings empty is not registered, and the error names the
        /// missing keys. Other providers register as normal.
        /// </summary>
        internal static bool HasRequiredDna(ref OASISResult<IOASISStorageProvider> result, string provider, object block,
            params (string Key, string Value)[] settings)
        {
            var missing = settings.Where(setting => block == null || string.IsNullOrWhiteSpace(setting.Value))
                .Select(setting => $"OASIS.StorageProviders.{provider}.{setting.Key}").ToArray();
            if (missing.Length == 0)
                return true;

            OASISErrorHandling.HandleError(ref result,
                $"{provider} was not registered: the OASIS DNA must set {string.Join(", ", missing)}. No network is assumed when one is missing.");
            return false;
        }
    }
}
