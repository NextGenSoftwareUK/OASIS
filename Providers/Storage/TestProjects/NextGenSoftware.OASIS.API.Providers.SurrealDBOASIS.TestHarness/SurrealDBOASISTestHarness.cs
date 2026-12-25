using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.TestHarness
{
    /// <summary>
    /// Console harness that walks the full CRUD surface against a live backend.
    /// Configure with SURREALDBOASIS_&lt;PARAM&gt; environment variables.
    /// </summary>
    public static class SurrealDBOASISTestHarness
    {
        public static async Task Main()
        {
            Console.WriteLine("SurrealDBOASIS Test Harness");
            Console.WriteLine(new string('-', 60));

            var provider = SurrealDBOASISTestFactory.Create();

            var activated = await provider.ActivateProviderAsync();
            Console.WriteLine(activated.IsError
                ? $"FAIL  activate: {activated.Message}"
                : "PASS  activate");

            if (activated.IsError)
            {
                Console.WriteLine($"\nSet the SURREALDBOASIS_* environment variables and try again.");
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

            var actor = Guid.NewGuid();
            var tagged = new Holon { Id = Guid.NewGuid(), Name = "cql harness", CreatedByAvatarId = actor, IsNewHolon = true,
                MetaData = new() { ["rank"] = 7L } };
            var savedTagged = await provider.SaveHolonAsync(tagged);
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.SurrealDBOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.SurrealDBOASIS, new[] { tagged.Id }).Result).Result
                .Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 7).Result;
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.SurrealDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.SurrealDBOASIS, provider.QueryCapabilities) });
            var found = plan.IsError ? null : await provider.ExecuteCosmicQueryAsync(plan.Result);
            Console.WriteLine(savedTagged.IsError || found == null || found.IsError || found.Result.Count != 1
                ? $"FAIL  CQL metadata filter: {savedTagged.Message} {plan.Message} {found?.Message}" : "PASS  CQL metadata filter");
            await provider.DeleteHolonAsync(tagged.Id);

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
