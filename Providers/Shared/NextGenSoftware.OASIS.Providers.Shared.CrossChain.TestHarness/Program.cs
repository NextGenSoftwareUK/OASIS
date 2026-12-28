using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.CrossChain;
using NextGenSoftware.OASIS.API.Providers.AxelarOASIS;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.TestHarness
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
            ICrossChainTracker tracker = new AxelarOASIS();
            var found = await tracker.GetTransfersBySourceTxAsync(Environment.GetEnvironmentVariable("CROSSCHAIN_SOURCE_TX") ?? "0x" + new string('0', 63) + "1");
            Check("query " + found.Message, !found.IsError);
            foreach (var transfer in found.Result) Console.WriteLine(transfer);
            return 0;
        }
    }
}
