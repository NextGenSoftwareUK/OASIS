using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.FirebaseOASIS;

namespace NextGenSoftware.OASIS.API.Providers.FirebaseOASIS.TestHarness
{
    /// <summary>
    /// Console harness that walks the full CRUD surface against a live backend.
    /// Configure with FIREBASEOASIS_&lt;PARAM&gt; environment variables.
    /// </summary>
    public static class FirebaseOASISTestHarness
    {
        public static async Task Main()
        {
            Console.WriteLine("FirebaseOASIS Test Harness");
            Console.WriteLine(new string('-', 60));

            // The Realtime Database emulator (Scripts/CI/chains/firebase.sh) addresses a database by namespace; the factory cannot pass one.
            var emulatorNamespace = Environment.GetEnvironmentVariable("OASIS_FIREBASE_NAMESPACE");
            var provider = string.IsNullOrWhiteSpace(emulatorNamespace)
                ? FirebaseOASISTestFactory.Create()
                : new FirebaseOASIS(Environment.GetEnvironmentVariable("FIREBASEOASIS_DATABASEURL")!, null,
                    new System.Net.Http.HttpClient(), emulatorNamespace);

            var activated = await provider.ActivateProviderAsync();
            Console.WriteLine(activated.IsError
                ? $"FAIL  activate: {activated.Message}"
                : "PASS  activate");

            if (activated.IsError)
            {
                Console.WriteLine($"\nSet the FIREBASEOASIS_* environment variables and try again.");
                return;
            }

            Console.WriteLine($"      name    : {provider.ProviderName}");

            var avatar = new Avatar
            {
                Id = Guid.NewGuid(),
                Username = $"oasis-harness-{Guid.NewGuid():N}",
                Email = $"oasis-harness-{Guid.NewGuid():N}@test.local"
            };

            var savedAvatar = await provider.SaveAvatarAsync(avatar);
            Console.WriteLine(savedAvatar.IsError ? $"FAIL  save avatar: {savedAvatar.Message}" : "PASS  save avatar");

            var loadedAvatar = await provider.LoadAvatarAsync(avatar.Id);
            Console.WriteLine(loadedAvatar.IsError ? $"FAIL  load avatar: {loadedAvatar.Message}" : "PASS  load avatar");

            var byUsername = await provider.LoadAvatarByUsernameAsync(avatar.Username);
            Console.WriteLine(byUsername.IsError ? $"FAIL  load by username: {byUsername.Message}" : "PASS  load by username");

            var holon = new Holon { Id = Guid.NewGuid(), Name = $"OASIS Harness Holon {Guid.NewGuid():N}" };

            var savedHolon = await provider.SaveHolonAsync(holon);
            Console.WriteLine(savedHolon.IsError ? $"FAIL  save holon: {savedHolon.Message}" : "PASS  save holon");

            var loadedHolon = await provider.LoadHolonAsync(holon.Id);
            Console.WriteLine(loadedHolon.IsError ? $"FAIL  load holon: {loadedHolon.Message}" : "PASS  load holon");

            var deletedHolon = await provider.DeleteHolonAsync(holon.Id);
            Console.WriteLine(deletedHolon.IsError ? $"FAIL  delete holon: {deletedHolon.Message}" : "PASS  delete holon");

            var deletedAvatar = await provider.DeleteAvatarAsync(avatar.Id, softDelete: true);
            Console.WriteLine(deletedAvatar.IsError ? $"FAIL  delete avatar: {deletedAvatar.Message}" : "PASS  delete avatar");

            var deactivated = await provider.DeActivateProviderAsync();
            Console.WriteLine(deactivated.IsError ? $"FAIL  deactivate: {deactivated.Message}" : "PASS  deactivate");

            Console.WriteLine(new string('-', 60));
            Console.WriteLine("Done.");
        }
    }
}
