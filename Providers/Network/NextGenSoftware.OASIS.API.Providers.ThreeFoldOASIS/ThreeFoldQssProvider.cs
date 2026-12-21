#nullable enable

using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;

/// <summary>
/// Persists OASIS data through a ThreeFold QSS S3-compatible gateway using the official AWS S3 SDK.
/// Connection string format:
/// https://qss.example?accessKey=...&amp;secretKey=...&amp;bucket=oasis&amp;useSSL=true
/// </summary>
public sealed class ThreeFoldOASIS : NextGenSoftware.OASIS.API.Providers.MinIOOASIS.MinIOOASIS
{
    private sealed record Settings(string Endpoint, string AccessKey, string SecretKey, string Bucket, bool UseSsl, string? TfChainRpc);

    protected override NextGenSoftware.OASIS.API.Core.Enums.ProviderType StorageProviderType
        => NextGenSoftware.OASIS.API.Core.Enums.ProviderType.ThreeFoldOASIS;

    public ThreeFoldOASIS(string connectionString) : this(Parse(connectionString))
    {
    }

    public ThreeFoldOASIS(string endpoint, string accessKey, string secretKey, string bucketName = "oasis", bool useSSL = true)
        : base(endpoint, accessKey, secretKey,
            () => NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("OASIS_THREEFOLD_STORAGE_KEY"),
            bucketName, useSSL)
    {
        SetIdentity();
    }

    public ThreeFoldOASIS(Amazon.S3.IAmazonS3 client, string bucketName, Func<byte[]> storageKeyResolver,
        string keyPrefix = "oasis/", bool ownsClient = false)
        : base(client, bucketName, storageKeyResolver, keyPrefix, ownsClient)
    {
        SetIdentity();
    }

    /// <summary>TFChain JSON-RPC endpoint for twin (identity) reads; set with the <c>tfchainRpc</c> connection-string value.</summary>
    public string? TfChainRpcUrl { get; set; }

    /// <summary>Loads a TFChain twin (the ThreeFold identity) by twin id over Substrate RPC.</summary>
    public async System.Threading.Tasks.Task<NextGenSoftware.OASIS.Common.OASISResult<TfChainTwin>> LoadTfChainTwinAsync(uint twinId)
    {
        if (string.IsNullOrWhiteSpace(TfChainRpcUrl))
            return new NextGenSoftware.OASIS.Common.OASISResult<TfChainTwin> { IsError = true, Message = "ThreeFoldOASIS: TfChainRpcUrl is not configured." };
        using var reader = new TfChainTwinReader(TfChainRpcUrl);
        return await reader.LoadTwinAsync(twinId);
    }

    private void SetIdentity()
    {
        ProviderName = "ThreeFoldOASIS";
        ProviderDescription = "ThreeFold QSS provider (S3-compatible object storage via AWSSDK.S3)";
        ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.ThreeFoldOASIS);
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
    }

    private ThreeFoldOASIS(Settings settings)
        : this(settings.Endpoint, settings.AccessKey, settings.SecretKey, settings.Bucket, settings.UseSsl)
    {
        TfChainRpcUrl = settings.TfChainRpc;
    }

    private static Settings Parse(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("ThreeFold QSS connection string is required.", nameof(connectionString));

        var uri = new Uri(connectionString);
        var values = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1]), StringComparer.OrdinalIgnoreCase);
        values.TryGetValue("accessKey", out string? accessKey);
        values.TryGetValue("secretKey", out string? secretKey);
        values.TryGetValue("bucket", out string? bucket);
        values.TryGetValue("useSSL", out string? useSslText);
        values.TryGetValue("tfchainRpc", out string? tfchainRpc);
        if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
            throw new ArgumentException("ThreeFold QSS accessKey and secretKey are required.", nameof(connectionString));

        return new Settings(uri.GetLeftPart(UriPartial.Authority), accessKey, secretKey,
            string.IsNullOrWhiteSpace(bucket) ? "oasis" : bucket,
            !bool.TryParse(useSslText, out bool useSsl) || useSsl,
            string.IsNullOrWhiteSpace(tfchainRpc) ? null : tfchainRpc);
    }
}
