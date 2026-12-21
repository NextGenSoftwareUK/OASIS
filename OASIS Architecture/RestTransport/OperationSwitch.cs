using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HotChocolate;
using HotChocolate.Execution.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    /// <summary>
    /// Lets an operator take individual operations out of service without a new build. OASIS_DISABLED_OPERATIONS holds
    /// entries separated by commas, semicolons or new lines; it is empty by default and read once, at startup.
    /// <code>
    /// /api/reports*            any request whose path starts with /api/reports (REST, gRPC, or a whole endpoint)
    /// DELETE /api/reports/*    the same, for one HTTP method
    /// graphql:createReport     a root GraphQL field
    /// mcp:report_create        an MCP tool
    /// </code>
    /// "*" matches any characters and letter case is ignored. Disabled requests and tools answer 503; a disabled
    /// GraphQL field answers with the error code OPERATION_DISABLED. An entry that cannot be read stops the host from
    /// starting, so a typing mistake is never mistaken for a disabled operation.
    /// </summary>
    public sealed class OperationSwitch
    {
        public const string Variable = "OASIS_DISABLED_OPERATIONS";
        public const string Code = "OPERATION_DISABLED";
        private const string Message = "This operation is temporarily unavailable.";

        private static readonly Regex Entry = new(
            @"\A(?:(?<kind>graphql|mcp):(?<name>[\w*.\-]+)|(?:(?<verb>[A-Za-z]+)\s+)?(?<path>/\S*))\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private readonly List<(string? Verb, Regex Path)> _paths = new();
        private readonly List<Regex> _fields = new();
        private readonly List<Regex> _tools = new();

        public OperationSwitch(string? entries)
        {
            foreach (var value in (entries ?? string.Empty).Split(new[] { ',', ';', '\n', '\r' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var match = Entry.Match(value);
                if (!match.Success)
                    throw new InvalidOperationException($"{Variable} has an entry that cannot be read: '{value}'.");
                if (match.Groups["kind"].Success)
                    (match.Groups["kind"].Value.Equals("mcp", StringComparison.OrdinalIgnoreCase) ? _tools : _fields).Add(Pattern(match.Groups["name"].Value));
                else
                    _paths.Add((match.Groups["verb"].Success ? match.Groups["verb"].Value : null, Pattern(Trim(match.Groups["path"].Value))));
            }
        }

        public static OperationSwitch FromEnvironment() => new(Environment.GetEnvironmentVariable(Variable));

        public bool DisablesRequest(string method, string path) => _paths.Any(entry =>
            (entry.Verb == null || entry.Verb.Equals(method, StringComparison.OrdinalIgnoreCase)) && entry.Path.IsMatch(Trim(path)));

        public bool DisablesField(string name) => _fields.Any(field => field.IsMatch(name));

        public bool DisablesTool(string name) => _tools.Any(tool => tool.IsMatch(name));

        internal void AddTo(IServiceCollection services)
        {
            if (_fields.Count == 0) return;
            services.AddGraphQL().UseField(next => async context =>
            {
                if (!context.Path.Parent.IsRoot || !DisablesField(context.Selection.Field.Name))
                {
                    await next(context);
                    return;
                }
                context.ReportError(ErrorBuilder.New().SetMessage(Message).SetCode(Code).SetPath(context.Path).Build());
                context.Result = null;
            });
        }

        internal void AddTo(IApplicationBuilder app)
        {
            if (_paths.Count == 0 && _tools.Count == 0) return;
            app.Use(async (context, next) =>
            {
                var request = context.Request;
                // A browser's preflight carries no operation; let CORS answer it so the page can read the 503 that follows.
                if (!HttpMethods.IsOptions(request.Method) &&
                    (DisablesRequest(request.Method, request.PathBase + request.Path) || await CallsDisabledToolAsync(request)))
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    context.Response.Headers.AccessControlAllowOrigin = "*";
                    await context.Response.WriteAsJsonAsync(new { isError = true, errorCode = Code, message = Message });
                    return;
                }
                await next();
            });
        }

        private async Task<bool> CallsDisabledToolAsync(HttpRequest request)
        {
            if (_tools.Count == 0 || !HttpMethods.IsPost(request.Method) || !request.Path.StartsWithSegments("/mcp")) return false;
            request.EnableBuffering();
            try
            {
                using var body = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
                var calls = body.RootElement.ValueKind == JsonValueKind.Array
                    ? body.RootElement.EnumerateArray().ToArray() : new[] { body.RootElement };
                // Every "params.name" counts, so a repeated property cannot hide the one that will be used.
                return calls.SelectMany(call => Values(call, "params")).SelectMany(parameters => Values(parameters, "name"))
                    .Any(name => name.ValueKind == JsonValueKind.String && DisablesTool(name.GetString()!));
            }
            catch (JsonException)
            {
                return true; // Unreadable, so it cannot be shown to be an enabled tool.
            }
            finally
            {
                request.Body.Position = 0;
            }
        }

        private static IEnumerable<JsonElement> Values(JsonElement element, string name) => element.ValueKind != JsonValueKind.Object
            ? Enumerable.Empty<JsonElement>()
            : element.EnumerateObject().Where(property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(property => property.Value);

        private static string Trim(string path) => path.Length > 1 ? path.TrimEnd('/') : path;

        private static Regex Pattern(string value) => new(@"\A" + Regex.Escape(value).Replace(@"\*", ".*") + @"\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking);
    }
}
