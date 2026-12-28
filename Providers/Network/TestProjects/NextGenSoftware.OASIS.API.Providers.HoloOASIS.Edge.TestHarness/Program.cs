using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge;
using NextGenSoftware.OASIS.Edge.Runtime.Holochain;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Edge.TestHarness
{
    public static class Program
    {
        private static string Required(string name)
            => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

        private static void Check(string step, bool passed)
        {
            if (!passed) throw new InvalidOperationException("FAIL " + step);
            Console.WriteLine("PASS " + step);
        }

        public static async Task<int> Main()
        {
            var session = new HolochainAndroidAppSession
            {
                Port = int.Parse(Required("OASIS_HOLO_APP_PORT")),
                AuthenticationToken = Convert.FromBase64String(Required("OASIS_HOLO_APP_TOKEN"))
            };
            var connected = await new HoloNetEdgeSessionFactory().ConnectAsync(
                Environment.GetEnvironmentVariable("OASIS_HOLO_APP_ID") ?? "oasis", session, CancellationToken.None);
            Check("connect " + connected.Message, !connected.IsError);
            await connected.Result.DisposeAsync();
            Check("disconnect", true);
            return 0;
        }
    }
}
