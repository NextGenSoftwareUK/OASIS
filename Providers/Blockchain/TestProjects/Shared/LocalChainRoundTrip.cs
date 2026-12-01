using System;
using System.Numerics;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.Providers.TestHarnessSupport
{
    /// <summary>
    /// Shared by the chain provider TestHarnesses. When a local chain is configured (see
    /// Scripts/CI/deploy_harness_evm.cjs) the harness runs one real save and load round trip against it instead of its
    /// usual public-testnet examples, and prints PASS or FAIL for each step.
    /// </summary>
    internal static class LocalChainRoundTrip
    {
        /// <returns>False when no local chain is configured, so the caller carries on as before.</returns>
        public static async Task<bool> RunAsync(string name, Func<string, string, string, BigInteger, IOASISStorageProvider> create)
        {
            var rpc = Environment.GetEnvironmentVariable("OASIS_LOCAL_EVM_RPC");

            if (string.IsNullOrWhiteSpace(rpc))
                return false;

            var provider = create(rpc, Required("OASIS_LOCAL_EVM_PRIVATE_KEY"), Required("OASIS_LOCAL_EVM_CONTRACT_" + name),
                BigInteger.Parse(Required("OASIS_LOCAL_EVM_CHAIN_ID")));

            await RoundTripAsync(provider);
            return true;
        }

        /// <summary>Activates, then saves, loads and compares one avatar and one holon, printing PASS or FAIL.</summary>
        public static async Task RoundTripAsync(IOASISStorageProvider provider)
        {
            var activation = await provider.ActivateProviderAsync();

            if (!Report("activate", !activation.IsError, activation.Message))
                return;

            var suffix = Guid.NewGuid().ToString("N");
            var avatar = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = "harness-" + suffix,
                Email = "harness-" + suffix + "@example.com",
                FirstName = "Harness"
            };

            var savedAvatar = await provider.SaveAvatarAsync(avatar);

            if (Report("save avatar", !savedAvatar.IsError, savedAvatar.Message))
            {
                var loaded = await provider.LoadAvatarAsync(avatar.Id);
                Report("load avatar", !loaded.IsError && loaded.Result?.Id == avatar.Id && loaded.Result.Username == avatar.Username,
                    loaded.Message);
            }

            var holon = new Holon { Id = Guid.NewGuid(), Name = "harness-" + suffix };
            var savedHolon = await provider.SaveHolonAsync(holon);

            if (Report("save holon", !savedHolon.IsError, savedHolon.Message))
            {
                var loaded = await provider.LoadHolonAsync(holon.Id);
                Report("load holon", !loaded.IsError && loaded.Result?.Id == holon.Id && loaded.Result.Name == holon.Name,
                    loaded.Message);
            }

            await provider.DeActivateProviderAsync();
        }

        private static bool Report(string step, bool passed, string message)
        {
            Console.WriteLine(passed ? "PASS  " + step : "FAIL  " + step + ": " + message);
            return passed;
        }

        private static string Required(string variable)
            => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
                ? value
                : throw new InvalidOperationException("The local chain is configured but " + variable + " is not set.");
    }
}
