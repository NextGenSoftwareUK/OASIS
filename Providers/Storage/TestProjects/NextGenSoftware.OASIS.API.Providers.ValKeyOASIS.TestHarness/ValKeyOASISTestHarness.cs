using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ValKeyOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.TestHarness
{
    public class ValKeyOASISTestHarness
    {
        private static ValKeyOASIS _provider = null!;

        public static async Task Main(string[] args)
        {
            // record-store write|verify <id>: run either side of a server restart or crash.
            if (args.Length > 0 && args[0] == "record-store")
            {
                await NextGenSoftware.OASIS.API.Providers.RecordStoreTesting.RecordStoreHarness.RunAsync(args, "VALKEYOASIS_CONNECTIONSTRING", async text =>
                {
                    var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
                    var store = new NextGenSoftware.OASIS.API.Providers.ValKeyOASIS.ValKeyOASIS(text, () => (byte[])key.Clone());
                    var opened = await store.ActivateProviderAsync();
                    if (opened.IsError) throw new System.InvalidOperationException(opened.Message);
                    return store;
                });
                return;
            }

            var connStr = Environment.GetEnvironmentVariable("VALKEY_CONN") ?? "localhost:6379";
            Console.WriteLine($"ValKeyOASIS Test Harness - {connStr}");
            _provider = new ValKeyOASIS(connStr);

            await TestProviderActivation();
            TestProviderInformation();
            await TestAvatarOperations();
            await TestHolonOperations();
            await TestProviderDeactivation();

            Console.WriteLine("\nAll tests complete. Press any key to exit.");
            Console.ReadKey();
        }

        private static async Task TestProviderActivation()
        {
            Console.WriteLine("\n--- Provider Activation ---");
            var r = await _provider.ActivateProviderAsync();
            Console.WriteLine(r.IsError ? $"FAIL: {r.Message}" : "PASS: activated");
        }

        private static void TestProviderInformation()
        {
            Console.WriteLine("\n--- Provider Information ---");
            Console.WriteLine($"Name:    {_provider.ProviderName}");
            Console.WriteLine($"Version: {_provider.GetProviderVersion()}");
        }

        private static async Task TestAvatarOperations()
        {
            Console.WriteLine("\n--- Avatar Operations ---");
            var avatar = new Avatar { Id = Guid.NewGuid(), Username = "valkey-harness", Email = "valkey-harness@test.com" };
            var s = await _provider.SaveAvatarAsync(avatar);
            Console.WriteLine(s.IsError ? $"FAIL Save: {s.Message}" : "PASS Save");
            var l = await _provider.LoadAvatarAsync(avatar.Id);
            Console.WriteLine(l.IsError ? $"FAIL Load: {l.Message}" : "PASS Load");
            var d = await _provider.DeleteAvatarAsync(avatar.Id, softDelete: true);
            Console.WriteLine(d.IsError ? $"FAIL Delete: {d.Message}" : "PASS Delete");
        }

        private static async Task TestHolonOperations()
        {
            Console.WriteLine("\n--- Holon Operations ---");
            var holon = new Holon { Id = Guid.NewGuid(), Name = "ValKey Harness Holon" };
            var s = await _provider.SaveHolonAsync(holon);
            Console.WriteLine(s.IsError ? $"FAIL Save: {s.Message}" : "PASS Save");
            var l = await _provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(l.IsError ? $"FAIL Load: {l.Message}" : "PASS Load");
            var d = await _provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(d.IsError ? $"FAIL Delete: {d.Message}" : "PASS Delete");
        }

        private static async Task TestProviderDeactivation()
        {
            Console.WriteLine("\n--- Provider Deactivation ---");
            var r = await _provider.DeActivateProviderAsync();
            Console.WriteLine(r.IsError ? $"FAIL: {r.Message}" : "PASS: deactivated");
        }
    }
}
