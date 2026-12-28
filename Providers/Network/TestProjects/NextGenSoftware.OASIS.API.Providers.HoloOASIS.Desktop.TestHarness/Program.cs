using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using Adapter = NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.TestHarness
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
            var provider = new Adapter(Required("OASIS_HOLOCHAIN_ADMIN_URI"));
            var activated = await provider.ActivateProviderAsync();
            Check("activate " + activated.Message, !activated.IsError);
            var holon = new Holon { Id = Guid.NewGuid(), Name = "holo-harness-" + Guid.NewGuid().ToString("N") };
            var saved = await provider.SaveHolonAsync(holon);
            Check("save " + saved.Message, !saved.IsError);
            var loaded = await provider.LoadHolonAsync(holon.Id);
            Check("load " + loaded.Message, !loaded.IsError && loaded.Result.Name == holon.Name);
            await provider.DeActivateProviderAsync();
            return 0;
        }
    }
}
