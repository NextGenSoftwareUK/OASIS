using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS
{
    /// <summary>Canonical OASIS record policy over the real D1 parameterized SQL API.</summary>
    public partial class CloudflareD1OASIS : KeyValueStorageProviderBase, IDisposable
    {
        public CloudflareD1OASIS(string accountId, string databaseId, string apiToken)
            : this(D1KeyValueBackend.ForCloud(accountId, databaseId, apiToken)) { }

        /// <summary>Connects explicitly to Cloudflare's first-party local D1 Explorer API.</summary>
        public static CloudflareD1OASIS FromLocalExplorer(Uri explorerApi, string databaseId)
            => new CloudflareD1OASIS(D1KeyValueBackend.ForLocalExplorer(explorerApi, databaseId));

        private CloudflareD1OASIS(D1KeyValueBackend backend) : base(backend)
        {
            ProviderName = "CloudflareD1OASIS";
            ProviderDescription = "Cloudflare D1 canonical OASIS records through parameterized native SQL.";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.CloudflareD1OASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
        }

        // D1's existing public default is soft deletion; keep one shared lifecycle owner.
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id) => DeleteHolonRecordAsync(id, true);
        public override Task<OASISResult<IHolon>> DeleteHolonAsync(string pk) => DeleteHolonRecordAsync(pk, true);
        public override OASISResult<IHolon> DeleteHolon(Guid id) => DeleteHolonAsync(id).GetAwaiter().GetResult();
        public override OASISResult<IHolon> DeleteHolon(string pk) => DeleteHolonAsync(pk).GetAwaiter().GetResult();

        /// <summary>Explicitly chooses retained tombstones or permanent record/history/index removal.</summary>
        public Task<OASISResult<IHolon>> DeleteHolonAsync(Guid id, bool softDelete) => DeleteHolonRecordAsync(id, softDelete);
        public OASISResult<IHolon> DeleteHolon(Guid id, bool softDelete) => DeleteHolonAsync(id, softDelete).GetAwaiter().GetResult();

        public void Dispose()
        {
            IsProviderActivated = false;
            ((D1KeyValueBackend)Backend).Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
