using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.EclipseOASIS
{
    /// <summary>
    /// OASIS provider for Eclipse, a Solana VM (SVM) L2 settled on Ethereum with Celestia data availability.
    /// Eclipse runs unmodified Solana programs and serves the Solana JSON-RPC, so storage is the shipping
    /// <see cref="SolanaOASIS"/> implementation (signed transactions, encrypted records) against the Eclipse RPC; every
    /// storage member forwards to it (EclipseOASIS.Storage.cs). Records it writes carry Eclipse storage keys so routing retains the composing
    /// provider identity. The previous implementation rejected every write and only read raw transactions.
    /// </summary>
    public partial class EclipseOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider
    {
        public const string MainnetRpc = "https://mainnetbeta-rpc.eclipse.xyz";
        private readonly SolanaOASIS _solana;

        /// <param name="rpcUrl">Eclipse (Solana-compatible) JSON-RPC endpoint.</param>
        /// <param name="privateKey">Base58 64-byte Solana keypair of the funded storage account.</param>
        /// <param name="publicKey">Base58 public key of that account.</param>
        public EclipseOASIS(string rpcUrl = MainnetRpc, string privateKey = "", string publicKey = "")
        {
            _solana = new SolanaOASIS(rpcUrl, privateKey, publicKey, Core.Enums.ProviderType.EclipseOASIS);
            ProviderName = "EclipseOASIS";
            ProviderDescription = "Eclipse SVM L2 Provider — Solana VM on Ethereum settlement with Celestia DA";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.EclipseOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
        }

        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
        static bool Near(System.Collections.Generic.IDictionary<string, object> md, long la, long lo, int rad)
            => md != null && md.TryGetValue("Latitude", out var x) && md.TryGetValue("Longitude", out var y)
               && double.TryParse(x?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a)
               && double.TryParse(y?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b)
               && NextGenSoftware.OASIS.API.Core.Helpers.GeoHelper.CalculateDistance(la / 1e6d, lo / 1e6d, a, b) <= rad;
            var all = LoadAllAvatars();
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading avatars: {all.Message}", all.Exception); return result; }
            var nearby = new List<IAvatar>();
            foreach (var avatar in all.Result) if (Near(avatar?.MetaData, geoLat, geoLong, radiusInMeters)) nearby.Add(avatar);
            result.Result = nearby;
            return result;
        }
        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
        static bool Near(System.Collections.Generic.IDictionary<string, object> md, long la, long lo, int rad)
            => md != null && md.TryGetValue("Latitude", out var x) && md.TryGetValue("Longitude", out var y)
               && double.TryParse(x?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a)
               && double.TryParse(y?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b)
               && NextGenSoftware.OASIS.API.Core.Helpers.GeoHelper.CalculateDistance(la / 1e6d, lo / 1e6d, a, b) <= rad;
            var all = LoadAllHolons(Type);
            if (all.IsError || all.Result == null) { OASISErrorHandling.HandleError(ref result, $"Error loading holons: {all.Message}", all.Exception); return result; }
            var nearby = new List<IHolon>();
            foreach (var holon in all.Result) if (Near(holon?.MetaData, geoLat, geoLong, radiusInMeters)) nearby.Add(holon);
            result.Result = nearby;
            return result;
        }
    }
}
