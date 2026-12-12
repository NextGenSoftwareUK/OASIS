using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS.UnitTests;

/// <summary>User objects shaped as Privy's GET /v1/users/{id} documents them (https://docs.privy.io/api-reference/users/get).</summary>
[TestClass]
public class MapUserTests
{
    [TestMethod]
    public void ReadsDidEmailWalletAndOasisId()
    {
        var oasisId = Guid.NewGuid();
        var user = JObject.Parse($$"""
        { "id": "did:privy:cm1", "created_at": 1731974895,
          "email": { "address": "a@example.com" }, "wallet": { "address": "0xabc" },
          "linked_accounts": [ { "type": "email", "address": "a@example.com" } ],
          "custom_metadata": { "oasis_id": "{{oasisId}}", "username": "alice" } }
        """);
        var a = PrivyServerWalletsOASIS.MapUser(user);
        Assert.AreEqual(oasisId, a.Id);
        Assert.AreEqual("did:privy:cm1", a.ProviderUniqueStorageKey[ProviderType.PrivyServerWalletsOASIS]);
        Assert.AreEqual("a@example.com", a.Email);
        Assert.AreEqual("0xabc", a.MetaData["wallet_address"]);
    }

    [TestMethod]
    public void UserWithoutOasisIdKeepsGeneratedId()
    {
        var a = PrivyServerWalletsOASIS.MapUser(JObject.Parse("""{ "id": "did:privy:cm2", "custom_metadata": { "oasis_id": "not-a-guid" } }"""));
        Assert.AreEqual("did:privy:cm2", a.ProviderUniqueStorageKey[ProviderType.PrivyServerWalletsOASIS]);
        Assert.AreEqual("", a.Email);
    }
}
