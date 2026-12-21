using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS.IntegrationTests;

/// <summary>
/// Real Privy app (PRIVY_TEST_APP_ID / PRIVY_TEST_APP_SECRET, see ACTIONS-FOR-DAVID): creates a throwaway user through
/// POST /v1/users, then exercises the Guid and email paths of the provider and deletes the user.
/// </summary>
[TestClass]
public class PrivyGuidLookupTests
{
    [TestMethod]
    public async Task GuidAndEmailPathsRoundTripARealUser()
    {
        string appId = Environment.GetEnvironmentVariable("PRIVY_TEST_APP_ID"), secret = Environment.GetEnvironmentVariable("PRIVY_TEST_APP_SECRET");
        if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(secret)) { Assert.Inconclusive("PRIVY_TEST_APP_ID and PRIVY_TEST_APP_SECRET are not set."); return; }

        string email = $"oasis-ci-{Guid.NewGuid():N}@example.com";
        using var http = new HttpClient { BaseAddress = new Uri("https://auth.privy.io/api/v1/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(appId + ":" + secret)));
        http.DefaultRequestHeaders.Add("privy-app-id", appId);
        var create = await http.PostAsync("users", new StringContent(
            new JObject { ["linked_accounts"] = new JArray(new JObject { ["type"] = "email", ["address"] = email }) }.ToString(), Encoding.UTF8, "application/json"));
        string created = await create.Content.ReadAsStringAsync();
        Assert.IsTrue(create.IsSuccessStatusCode, created);
        string did = JObject.Parse(created)["id"]!.ToString();

        var provider = new PrivyServerWalletsOASIS(appId, secret);
        try
        {
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
            var byEmail = await provider.LoadAvatarByEmailAsync(email);
            Assert.IsFalse(byEmail.IsError, byEmail.Message);
            var oasisId = Guid.NewGuid();
            byEmail.Result.Id = oasisId;
            Assert.IsFalse((await provider.SaveAvatarAsync(byEmail.Result)).IsError);

            var byId = await provider.LoadAvatarAsync(oasisId);
            Assert.IsFalse(byId.IsError, byId.Message);
            Assert.AreEqual(did, byId.Result.ProviderUniqueStorageKey[ProviderType.PrivyServerWalletsOASIS]);
            Assert.AreEqual(oasisId, byId.Result.Id);

            var detail = await provider.LoadAvatarDetailAsync(oasisId);
            Assert.IsFalse(detail.IsError, detail.Message);
            Assert.AreEqual(email, detail.Result.Email);

            var export = await provider.ExportAllDataForAvatarByIdAsync(oasisId);
            Assert.IsFalse(export.IsError, export.Message);
            Assert.IsTrue(export.Result.Any(h => (string)h.MetaData["privy_did"] == did));

            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).Result.Any(a => a.Id == oasisId));

            var deleted = await provider.DeleteAvatarByEmailAsync(email);
            Assert.IsFalse(deleted.IsError, deleted.Message);
            did = null;
            Assert.IsTrue((await provider.LoadAvatarAsync(oasisId)).IsError);
        }
        finally
        {
            if (did != null) await http.DeleteAsync($"users/{Uri.EscapeDataString(did)}");
        }
    }
}
