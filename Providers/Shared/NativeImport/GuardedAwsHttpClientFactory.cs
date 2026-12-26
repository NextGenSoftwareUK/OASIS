#nullable enable
using System.Net.Http;
using Amazon.Runtime;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.Providers.Shared.NativeImport;

/// <summary>
/// HTTP clients for an AWS SDK client that talks to a caller-supplied endpoint (compiled into each provider that needs it):
/// every connection resolves the endpoint's host through <see cref="NativeConnectionGuard"/> and connects to the checked
/// addresses, so the name cannot answer differently after the guard has checked it. Redirects are not followed.
/// </summary>
internal sealed class GuardedAwsHttpClientFactory : HttpClientFactory
{
    public override HttpClient CreateHttpClient(IClientConfig clientConfig)
    {
        var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler(), disposeHandler: true);
        if (clientConfig.Timeout.HasValue) client.Timeout = clientConfig.Timeout.Value;
        return client;
    }

    /// <summary>Each native import builds its own client for one caller's endpoint; nothing is shared with other clients.</summary>
    public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

    public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => true;

    public override string GetConfigUniqueString(IClientConfig clientConfig) => "oasis-native-import-guarded";
}
