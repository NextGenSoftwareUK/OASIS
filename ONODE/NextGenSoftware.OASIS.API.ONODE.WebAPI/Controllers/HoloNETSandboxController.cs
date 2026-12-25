using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    public sealed record HoloNETSandboxValue(string Value);
    public sealed record HoloNETSandboxPost(string Name, string Text);
    public sealed record HoloNETSandboxRun(int? Players);
    public sealed record HoloNETSandboxComparison(int? Runs);
    public sealed record HoloNETSandboxRecord(string Text);

    /// <summary>
    /// The "With WEB4" mode of the HoloNET sandbox (sandbox.holonet.oasisomniverse.one): fixed HoloNET operations on the Holochain conductor
    /// this API runs for HoloOASIS. Answers 404 on nodes that do not run it. Each visitor is their own sandbox avatar (POST /api/sandbox/session).
    /// A separate process does the work, so a demo that fails or hangs only makes these calls answer 503 or 504.
    /// </summary>
    [Route("api/sandbox/holonet")]
    [ApiController]
    public class HoloNETSandboxController : OASISControllerBase
    {
        internal const string Sidecar = "HoloNETSandbox";
        private static readonly HttpClient Client = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(110) };

        private static string Endpoint => Environment.GetEnvironmentVariable("OASIS_HOLONET_SANDBOX_URL");
        private static bool IsOn => ProviderFaultGate.IsEnabled && !string.IsNullOrEmpty(Endpoint);

        /// <summary>Whether the conductor is stopped, starting or running. Asking does not start it; the first real call does.</summary>
        [HttpGet("status")]
        public async Task<IActionResult> GetStatus()
        {
            if (!IsOn) return Failed(404, "The HoloNET sandbox is not enabled on this server.");
            string state = "stopped", conductor = "running";
            string message = null;
            long? expectedSeconds = null;       // what the last start of each part that is not running took; null until one has been measured
            void Expect(JsonElement part) { if (part.GetProperty("startupSeconds") is { ValueKind: JsonValueKind.Number } took) expectedSeconds = (expectedSeconds ?? 0) + took.GetInt64(); }
            if (HoloOasisOnDemand.Current != null)
            {
                var part = JsonSerializer.SerializeToElement(HoloOasisOnDemand.Current.Status());
                conductor = part.GetProperty("state").GetString();
                if (conductor != "running") Expect(part);
                message = part.GetProperty("message").GetString();
            }
            using var sidecars = JsonDocument.Parse(await CqlSandboxSidecar.StatusAsync(HttpContext.RequestAborted) ?? "[]");
            foreach (var item in sidecars.RootElement.EnumerateArray())
                if (item.GetProperty("name").GetString() == Sidecar)
                {
                    state = item.GetProperty("state").GetString();
                    if (state != "running") Expect(item);
                }
            if (conductor != "running") state = conductor;       // the sandbox cannot work before the conductor does
            return Ok(new OASISResult<object> { Result = new { ready = state == "running", state, expectedSeconds, message } });
        }

        /// <summary>The visitor's own keys and values, read back from Holochain.</summary>
        [Authorize]
        [HttpGet("data")]
        public Task<IActionResult> GetData() => ForwardAsync(HttpMethod.Get, "data");

        /// <summary>Saves one of the visitor's own values to Holochain.</summary>
        [Authorize]
        [HttpPut("data/{key}")]
        public Task<IActionResult> SaveData(string key, [FromBody] HoloNETSandboxValue body) => ForwardAsync(HttpMethod.Put, "data/" + Uri.EscapeDataString(key), body);

        /// <summary>Deletes one of the visitor's own values.</summary>
        [Authorize]
        [HttpDelete("data/{key}")]
        public Task<IActionResult> DeleteData(string key) => ForwardAsync(HttpMethod.Delete, "data/" + Uri.EscapeDataString(key));

        /// <summary>The latest messages on the board every visitor shares.</summary>
        [Authorize]
        [HttpGet("board")]
        public Task<IActionResult> GetBoard() => ForwardAsync(HttpMethod.Get, "board");

        /// <summary>Posts a message to the shared board.</summary>
        [Authorize]
        [HttpPost("board")]
        public Task<IActionResult> PostToBoard([FromBody] HoloNETSandboxPost body) => ForwardAsync(HttpMethod.Post, "board", body);

        /// <summary>Saves a record to Holochain with HoloNET, then reads the same record back with WEB4's own HoloOASIS provider.</summary>
        [Authorize]
        [HttpPost("records")]
        public Task<IActionResult> SaveAndReadRecord([FromBody] HoloNETSandboxRecord body) =>
            ForwardAsync(HttpMethod.Post, "records", new { text = body?.Text, holdForReader = true }, ReadWithWeb4Async);

        /// <summary>
        /// WEB4's first read from a sandbox app grants WEB4 a capability, which is written to the sandbox agent's own source chain. The
        /// sandbox writes nothing else to that chain until this read ends its hold (or the hold runs out), so the two never collide.
        /// </summary>
        private async Task<string> ReadWithWeb4Async(string answer)
        {
            var saved = JsonDocument.Parse(answer).RootElement.GetProperty("result");
            try
            {
                var id = saved.GetProperty("id").GetGuid();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var conductor = HoloOasisDevelopmentConductor.Current ?? throw new InvalidOperationException("WEB4's conductor is not running.");
                var read = await conductor.ReadSandboxHolonAsync(saved.GetProperty("appId").GetString(), saved.GetProperty("instance").GetString(), id);
                if (read.IsError || read.Result == null) throw new InvalidOperationException("WEB4 could not read the record: " + read.Message);
                return RecordAnswer(saved, read.Result.Id, read.Result.Name, read.Result.Description, timer.Elapsed.TotalMilliseconds);
            }
            finally
            {
                if (saved.TryGetProperty("hold", out var hold) && hold.ValueKind == JsonValueKind.String)
                {
                    using var end = CreateRequest(HttpMethod.Delete, "records/hold/" + Uri.EscapeDataString(hold.GetString()), null, AvatarId,
                        NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext));
                    using var ended = await Client.SendAsync(end, CancellationToken.None);     // ends the hold even if the visitor has gone
                }
            }
        }

        internal static string RecordAnswer(JsonElement saved, Guid id, string name, string text, double milliseconds) => JsonSerializer.Serialize(new
        {
            isError = false,
            result = new
            {
                savedWithHoloNET = new { id = saved.GetProperty("id").GetString(), text = saved.GetProperty("text").GetString(), actionHash = saved.GetProperty("actionHash").GetString() },
                readWithWEB4 = new { provider = "HoloOASIS", id, name, text, ms = Math.Round(milliseconds, 1) },
                same = saved.GetProperty("id").GetGuid() == id && saved.GetProperty("text").GetString() == text
            }
        });

        /// <summary>Runs one of the fixed demos (api, client or orm) and returns its output.</summary>
        [Authorize]
        [HttpPost("demos/{name}")]
        public Task<IActionResult> RunDemo(string name) => ForwardAsync(HttpMethod.Post, "demos/" + Uri.EscapeDataString(name));

        /// <summary>Times the same save, load and delete on every host that runs the sandbox, 5 to 30 times, and says what the host is.</summary>
        [Authorize]
        [HttpPost("compare")]
        public Task<IActionResult> Compare([FromBody] HoloNETSandboxComparison body) => ForwardAsync(HttpMethod.Post, "compare", body);

        /// <summary>Starts a HyperNET run: 2 to 6 players join a zone, move, message each other and leave.</summary>
        [Authorize]
        [HttpPost("hypernet")]
        public Task<IActionResult> StartHyperNET([FromBody] HoloNETSandboxRun body) => ForwardAsync(HttpMethod.Post, "hypernet", body);

        /// <summary>What has happened in the visitor's own HyperNET run from event number "after", with the measured latency.</summary>
        [Authorize]
        [HttpGet("hypernet/{id}")]
        public Task<IActionResult> GetHyperNET(string id, [FromQuery] int after = 0) => ForwardAsync(HttpMethod.Get, "hypernet/" + Uri.EscapeDataString(id) + "?after=" + after);

        private async Task<IActionResult> ForwardAsync(HttpMethod method, string path, object body = null, Func<string, Task<string>> then = null)
        {
            if (!IsOn) return Failed(404, "The HoloNET sandbox is not enabled on this server.");
            var conductor = HoloOasisOnDemand.Current;
            var leased = false;
            try
            {
                if (conductor != null)
                {
                    await conductor.AcquireAsync(System.Threading.CancellationToken.None);      // a visitor who leaves must not stop it starting for the next one
                    leased = true;
                }
                await using var lease = await CqlSandboxSidecar.AcquireAsync(Sidecar, HttpContext.RequestAborted);
                using var request = CreateRequest(method, path, body, AvatarId, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext));
                using var response = await Client.SendAsync(request, HttpContext.RequestAborted);
                var content = await response.Content.ReadAsStringAsync(HttpContext.RequestAborted);
                if (then != null && response.IsSuccessStatusCode) content = await then(content);     // the conductor is still held for this
                return new ContentResult { StatusCode = (int)response.StatusCode, ContentType = "application/json", Content = content };
            }
            catch (TaskCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested)
            { return Failed(504, "The HoloNET sandbox did not answer in time. Try again in a moment."); }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TimeoutException)
            { return Failed(503, "The HoloNET sandbox's Holochain conductor is not running right now. Try again in a minute."); }
            finally { if (leased) conductor.Release(); }
        }

        internal static HttpRequestMessage CreateRequest(HttpMethod method, string path, object body, Guid avatarId, string address)
        {
            var request = new HttpRequestMessage(method, Endpoint + "/api/sandbox/holonet/" + path);
            request.Headers.Add("X-Sandbox-Token", Environment.GetEnvironmentVariable("OASIS_HOLONET_SANDBOX_TOKEN"));
            request.Headers.Add("X-Sandbox-Visitor", avatarId.ToString("N"));
            request.Headers.Add("X-Sandbox-Address", address ?? "unknown");
            if (body != null) request.Content = JsonContent.Create(body, body.GetType());
            return request;
        }

        private static ObjectResult Failed(int status, string message) => new(new OASISResult<object> { IsError = true, Message = message }) { StatusCode = status };
    }
}
