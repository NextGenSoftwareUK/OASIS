using System;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

/// <summary>OASIS records in a real LanceDB key/value table, using the embedded SDK or the cloud Arrow API.</summary>
public partial class LanceDBOASIS : KeyValueStorageProviderBase, IOASISDBStorageProvider, IDisposable
{
    internal const string RecordTable = "oasis_records_v2";

    /// <summary>Open an explicitly configured persistent local database through the official LanceDB SDK.</summary>
    public LanceDBOASIS(string databaseDirectory)
        : this(new LanceSdkKeyValueBackend(databaseDirectory)) { }

    /// <summary>Use an explicitly provisioned cloud key/value table. Existing legacy document tables are never modified.</summary>
    public LanceDBOASIS(string baseUrl, string apiKey, string project)
        : this(new LanceCloudKeyValueBackend(new NextGenSoftware.OASIS.Providers.Shared.ProviderHttpClient(), baseUrl, apiKey, project, ownsClient: true)) { }

    /// <summary>The caller retains ownership of its dedicated cloud HTTP client.</summary>
    public LanceDBOASIS(HttpClient http, string baseUrl, string apiKey, string project)
        : this(new LanceCloudKeyValueBackend(http, baseUrl, apiKey, project, ownsClient: false)) { }

    private LanceDBOASIS(IKeyValueBackend backend) : base(backend)
    {
        ProviderName = nameof(LanceDBOASIS);
        ProviderDescription = "LanceDB embedded SDK and cloud Arrow record storage.";
        ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.LanceDBOASIS);
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);
    }

    public override async Task<OASISResult<bool>> DeActivateProviderAsync()
    {
        try
        {
            if (Backend is LanceSdkKeyValueBackend sdk) await sdk.CloseSessionAsync().ConfigureAwait(false);
            return await base.DeActivateProviderAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        { return new OASISResult<bool> { IsError = true, ErrorCount = 1, ErrorCode = "LANCEDB_DEACTIVATION_FAILED",
            Message = "The owned LanceDB SDK session did not close.", Exception = error }; }
    }

    internal int? SdkProcessId => (Backend as LanceSdkKeyValueBackend)?.WorkerProcessId;
    public void Dispose() => (Backend as IDisposable)?.Dispose();
}
