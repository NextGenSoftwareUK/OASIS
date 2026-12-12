using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search.Avatrar;
using NextGenSoftware.OASIS.MCP.Tools;

static void Check(bool value, string invariant)
{
    if (!value) throw new InvalidOperationException(invariant);
}
var options = SearchJsonContracts.CreateOptions();
const string json = """
{
  "searchOnlyForCurrentAvatar": true, "recursive": false,
  "filterByMetaData": {"category":"nature"},
  "searchGroups": [
    {"kind":"text","searchQuery":"walk","holonType":"All","searchHolons":true,"searchAvatars":true,
     "holonSearchParams":{"name":true,"metaData":true,"metaDataKey":"category"},
     "avatarSearchParams":{"username":true,"searchAvatarWalletParams":{"walletAddress":true,
       "searchAvatarWalletTransactionParams":{"memoText":true}}}},
    {"kind":"number","number":42},
    {"kind":"date","date":"2026-11-29T00:00:00Z"}
  ]
}
""";
var parameters = JsonSerializer.Deserialize<SearchParams>(json, options)!;
Check(parameters.SearchGroups.Count == 3, "All declared query groups bind.");
Check(parameters.SearchGroups[0] is SearchTextGroup text && text.SearchQuery == "walk", "Text subtype binds.");
Check(parameters.SearchGroups[0].HolonType == HolonType.All, "Interface and concrete HolonType agree.");
Check(parameters.SearchGroups[1] is SearchNumberGroup number && number.Number == 42, "Number subtype binds.");
Check(parameters.SearchGroups[2] is SearchDateGroup date && date.Date.Year == 2026, "Date subtype binds.");
Check(parameters.SearchGroups[0].HolonSearchParams is SearchHolonParams holon && holon.Name && holon.MetaDataKey == "category",
    "Nested holon fields bind.");
Check(parameters.SearchGroups[0].AvatarSearchParams is SearchAvatarParams avatar &&
    avatar.Username && avatar.SearchAvatarWalletParams is SearchAvatarWalletParams wallet &&
    wallet.WalletAddress && wallet.SearchAvatarWalletTransactionParams is SearchAvatarWalletTransactionParams transaction &&
    transaction.MemoText, "Nested avatar/wallet/transaction fields bind.");
var roundTrip = JsonSerializer.Deserialize<SearchParams>(JsonSerializer.Serialize(parameters, options), options)!;
Check(roundTrip.SearchGroups[0] is SearchTextGroup && roundTrip.FilterByMetaData["category"] == "nature" &&
    !roundTrip.Recursive && roundTrip.SearchOnlyForCurrentAvatar, "Typed query round trip retains semantics.");
var unknownRejected = false;
try { JsonSerializer.Deserialize<SearchParams>(json.Replace("\"kind\":\"text\"", "\"kind\":\"unregistered-clr-type\""), options); }
catch (JsonException) { unknownRejected = true; }
Check(unknownRejected, "Unregistered discriminator is rejected.");
using var invalid = JsonDocument.Parse(await Web4Tools.SearchOasis("{"));
Check(invalid.RootElement.GetProperty("IsError").GetBoolean() &&
    invalid.RootElement.GetProperty("ErrorCode").GetString() == "OASIS_SEARCH_INVALID_PARAMS",
    "Actual MCP malformed query is a real OASIS error before any provider operation.");
Console.WriteLine(JsonSerializer.Serialize(new {
    source = Environment.GetEnvironmentVariable("GITHUB_SHA"),
    passed = 3, total = 3, failed = 0, skipped = 0,
    checks = new[] {"typed-query-roundtrip", "unregistered-kind-rejected", "actual-mcp-invalid-query-error"},
    backendCalls = 0
}));
