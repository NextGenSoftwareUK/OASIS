using System.Text.Json;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.Common;

// A failed result crosses the wire from a Newtonsoft host to a System.Text.Json client. Signed: Tess (Claude).
var sent = new OASISResult<int> { IsError = true, ErrorCode = "CODE", Message = "message", Result = 7 };
var wire = JsonConvert.SerializeObject(sent);
var received = System.Text.Json.JsonSerializer.Deserialize<OASISResult<int>>(wire,
    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
bool passed = received.IsError && received.ErrorCode == "CODE" && received.Message == "message" && received.Result == 7;
Console.WriteLine($"{(passed ? "PASS" : "FAIL")} result contract crosses the wire: {wire}");
return passed ? 0 : 1;
