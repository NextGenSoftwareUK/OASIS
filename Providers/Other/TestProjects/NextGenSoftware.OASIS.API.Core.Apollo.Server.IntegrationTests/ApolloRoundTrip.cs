using System;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Apollo.Server;

namespace NextGenSoftware.OASIS.API.Core.Apollo.Server.TestSupport;

/// <summary>
/// Starts the real Apollo server, asks it a GraphQL question and shuts it down. Needs 'npm ci' to have been run in the
/// server folder of the build output. Signed: Tess (Claude).
/// </summary>
public static class ApolloRoundTrip
{
    public static async Task RunAsync(Action<string> report)
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:4000/"), Timeout = TimeSpan.FromSeconds(5) };
        Task<HttpResponseMessage> Ask() => http.PostAsync("", new StringContent("{\"query\":\"{__typename}\"}", Encoding.UTF8, "application/json"));
        ApolloServer.StartServer();
        try
        {
            string answer = null;
            for (var attempt = 0; attempt < 60 && answer == null; attempt++)
            {
                try { answer = await (await Ask()).Content.ReadAsStringAsync(); }
                catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { await Task.Delay(1000); }
            }
            if (answer == null || !answer.Contains("\"Query\""))
                throw new InvalidOperationException("The Apollo server did not answer the GraphQL query: " + answer);
            report("server answered");
        }
        finally { ApolloServer.ShutdownServer(); }

        await Task.Delay(1000);
        try { await Ask(); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException) { report("server stopped"); return; }
        throw new InvalidOperationException("The Apollo server still answers after shutdown.");
    }
}
