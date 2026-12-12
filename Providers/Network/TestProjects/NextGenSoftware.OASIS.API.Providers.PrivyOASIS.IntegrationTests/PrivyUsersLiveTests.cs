using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PrivyOASIS.IntegrationTests
{
    /// <summary>Creates a throwaway user in a Privy test app, reads it back through the provider and deletes it.</summary>
    [TestClass]
    public class PrivyUsersLiveTests
    {
        private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value : throw new InvalidOperationException(name + " must be set to a Privy test app.");

        [TestMethod]
        public async Task AvatarOperationsAgainstPrivy()
        {
            var appId = Required("PRIVY_TEST_APP_ID");
            var secret = Required("PRIVY_TEST_APP_SECRET");
            var email = $"oasis-it-{Guid.NewGuid():N}@example.com";

            using var http = new HttpClient();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes($"{appId}:{secret}")));
            http.DefaultRequestHeaders.Add("privy-app-id", appId);
            using var created = await http.PostAsJsonAsync("https://api.privy.io/v1/users",
                new { linked_accounts = new[] { new { type = "email", address = email } } });
            created.EnsureSuccessStatusCode();

            var provider = new PrivyOASIS(appId, secret);
            var deleted = false;
            try
            {
                var byEmail = await provider.LoadAvatarByEmailAsync(email);
                Assert.IsFalse(byEmail.IsError, byEmail.Message);
                var avatar = byEmail.Result!;
                var did = avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.PrivyOASIS];

                Assert.AreEqual(avatar.Id, (await provider.LoadAvatarByProviderKeyAsync(did)).Result!.Id);
                Assert.AreEqual(email, (await provider.LoadAvatarAsync(avatar.Id)).Result!.Email);
                Assert.AreEqual(email, (await provider.LoadAvatarDetailAsync(avatar.Id)).Result!.Email);
                Assert.AreEqual(avatar.Id, (await provider.LoadAvatarDetailByEmailAsync(email)).Result!.Id);
                Assert.IsTrue((await provider.LoadAllAvatarsAsync()).Result!.Any(a => a.Id == avatar.Id));
                Assert.IsTrue((await provider.LoadAllAvatarDetailsAsync()).Result!.Any(a => a.Id == avatar.Id));

                var delete = await provider.DeleteAvatarByEmailAsync(email, softDelete: false);
                Assert.IsFalse(delete.IsError, delete.Message);
                deleted = true;
                Assert.IsTrue((await provider.LoadAvatarByProviderKeyAsync(did)).IsError);
            }
            finally
            {
                if (!deleted) await provider.DeleteAvatarByEmailAsync(email, softDelete: false);
            }
        }
    }
}
