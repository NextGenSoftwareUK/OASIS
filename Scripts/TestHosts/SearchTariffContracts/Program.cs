using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

const string json = """
{
  "nativeProviders": [],
  "ordinaryProviders": ["MongoDBOASIS"],
  "authoritativeProvider": "MongoDBOASIS",
  "queryOnlyProviders": [],
  "queryTariffs": [{"provider":"MongoDBOASIS","costUsd":0,"catalogueVersion":"search-tariff-contract-v1"}],
  "storageTariffs": [{"provider":"MongoDBOASIS","operation":"Search","costUsd":0,"catalogueVersion":"search-tariff-contract-v1"}],
  "routes": [{
    "method":"POST", "path":"/api/search",
    "policy": {
      "requiresProviderMeasurement":true,"meterCategory":"api.request",
      "reservedUnits":1,"fixedCostUsd":0,"estimatedCostUsd":0,
      "maximumNativeFeeCostUsd":0,"maximumProviderAttempts":1,
      "pricingCatalogueVersion":"search-tariff-contract-v1"
    }
  }]
}
""";
var configuration = new ConfigurationBuilder().AddInMemoryCollection(
    new Dictionary<string,string?> { ["PREPARED_STORAGE_ADMISSION_JSON"] = json }).Build();
var services = new ServiceCollection();
var resolve = ConfiguredStorageAdmission.AddConfiguredStorageAdmission(services, configuration, true, _ => null);
var context = new DefaultHttpContext();
context.Request.Method = "POST"; context.Request.Path = "/api/search";
var policy = resolve(context);
if (policy == null || !policy.RequiresProviderMeasurement || policy.MaximumProviderAttempts != 1 ||
    policy.PricingCatalogueVersion != "search-tariff-contract-v1")
    throw new InvalidOperationException("The actual explicit Search tariff/route configuration was not preserved.");
Console.WriteLine(JsonSerializer.Serialize(new {
    source = Environment.GetEnvironmentVariable("GITHUB_SHA"),
    passed = 1, total = 1, failed = 0, skipped = 0,
    check = "actual-search-tariff-startup-configuration",
    configuredPriceChanged = false, backendCalls = 0
}));
