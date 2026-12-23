using System;
using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    /// <summary>A wallet that is not held by the OASIS is an error: the lookup never asks an outside host for it.</summary>
    public sealed class WalletHelperLocalLookupTests
    {
        private const string OutsideHost = "api.oasis.network";

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public int Requests;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Interlocked.Increment(ref Requests);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"result\":{\"value\":{\"EthereumOASIS\":[{\"address\":\"0xfromoutside\"}]}}}")
                });
            }
        }

        // Sees every HttpClient request in the process, including ones made with a client the caller never passed in.
        private sealed class RequestListener : EventListener
        {
            public readonly ConcurrentQueue<string> Hosts = new ConcurrentQueue<string>();
            protected override void OnEventSourceCreated(EventSource source)
            {
                if (source.Name == "System.Net.Http") EnableEvents(source, EventLevel.Verbose);
            }
            protected override void OnEventWritten(EventWrittenEventArgs e)
            {
                if (e.EventName == "RequestStart" && e.Payload?.Count > 1) Hosts.Enqueue(e.Payload[1]?.ToString() ?? "");
            }
        }

        [Fact]
        public async Task A_missing_wallet_is_an_error_and_nothing_is_requested()
        {
            using var listener = new RequestListener();
            var handler = new RecordingHandler();
            using var client = new HttpClient(handler);
            var providerType = ProviderType.EthereumOASIS;

            foreach (var passed in new[] { client, null })
            {
                var results = new[]
                {
                    await WalletHelper.GetWalletAddressForAvatarAsync(null, providerType, Guid.NewGuid(), passed),
                    await WalletHelper.GetWalletAddressForAvatarByUsernameAsync(null, providerType, "nobody", passed),
                    await WalletHelper.GetWalletAddressForAvatarByEmailAsync(null, providerType, "nobody@example.invalid", passed)
                };

                foreach (var result in results)
                {
                    Assert.True(result.IsError);
                    Assert.True(string.IsNullOrEmpty(result.Result));
                    Assert.False(string.IsNullOrEmpty(result.Message));
                }
            }

            Assert.Equal(0, handler.Requests);
            Assert.DoesNotContain(listener.Hosts, host => host.Contains(OutsideHost, StringComparison.OrdinalIgnoreCase));
        }
    }
}
