using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    /// <summary>One REST route behind a generated gRPC method or GraphQL field.</summary>
    public sealed record RestRoute(string Verb, string Template);

    public sealed record RestOperationResult(int Status, string ContentType, string Body);

    /// <summary>
    /// Runs a generated gRPC/GraphQL operation through the host's own HTTP pipeline, so authentication,
    /// authorization, validation, rate limits and usage metering are exactly those of the REST route.
    /// Only generated route templates are ever requested; callers supply values, never paths.
    /// </summary>
    public sealed class RestOperationDispatcher
    {
        private static readonly Regex Parameter = new(@"\{\*{0,2}(\w+)[^{}]*\}", RegexOptions.Compiled);

        // Caller identity and request semantics travel with the operation; transport headers do not. The client address is
        // copied from the connection: replaying X-Forwarded-For after the outer request consumed it would let a caller choose it.
        private static readonly string[] ForwardedHeaders =
            { "Authorization", "Cookie", "Origin", "User-Agent", "Idempotency-Key", "Accept-Language", "X-Api-Key" };

        private RequestDelegate? _pipeline;
        private readonly IServiceScopeFactory _scopes;
        private readonly IHttpContextAccessor _accessor;

        public RestOperationDispatcher(IServiceScopeFactory scopes, IHttpContextAccessor accessor)
        {
            _scopes = scopes;
            _accessor = accessor;
        }

        public void Attach(RequestDelegate pipeline) => _pipeline = pipeline;

        /// <summary>Chooses the route whose parameters are all supplied, preferring the one that uses most of them.</summary>
        public static string? Resolve(IReadOnlyList<RestRoute> routes, IReadOnlyDictionary<string, string> path, out RestRoute? chosen, out string url)
        {
            chosen = null;
            url = string.Empty;
            var values = new Dictionary<string, string>(path, StringComparer.OrdinalIgnoreCase);
            if (values.Values.Any(v => v is "." or ".."))
                return "Path values cannot be '.' or '..'.";

            chosen = routes
                .Select(route => (route, names: Parameter.Matches(route.Template).Select(m => (m.Groups[1].Value, Optional: m.Value.EndsWith("?}"))).ToArray()))
                .Where(r => r.names.All(n => n.Optional || (values.TryGetValue(n.Item1, out var v) && v.Length > 0)))
                .Where(r => values.Keys.All(k => r.names.Any(n => n.Item1.Equals(k, StringComparison.OrdinalIgnoreCase))))
                .OrderByDescending(r => r.names.Length)
                .Select(r => r.route)
                .FirstOrDefault();
            if (chosen == null)
                return "The path values match no route. Routes: " + string.Join(", ", routes.Select(r => $"{r.Verb} {r.Template}"));

            url = Parameter.Replace(chosen.Template, m => values.TryGetValue(m.Groups[1].Value, out var v) ? Uri.EscapeDataString(v) : string.Empty).TrimEnd('/');
            return null;
        }

        public Task<RestOperationResult> InvokeAsync(IReadOnlyList<RestRoute> routes, IReadOnlyDictionary<string, string> path,
            IReadOnlyDictionary<string, string> query, string? bodyJson, CancellationToken cancellation = default, RestUpload? upload = null)
        {
            var outer = _accessor.HttpContext ?? throw new InvalidOperationException("No caller request is active.");
            if (_pipeline == null)
                throw new InvalidOperationException("UseRestOperationDispatcher() has not been called.");

            string? error = Resolve(routes, path, out var route, out var url);
            if (error != null)
                return Task.FromResult(new RestOperationResult(400, "text/plain", error));

            var request = new HttpRequestFeature
            {
                Method = route!.Verb,
                Protocol = "HTTP/1.1",
                Scheme = outer.Request.Scheme,
                PathBase = outer.Request.PathBase.Value ?? string.Empty,
                Path = "/" + url.TrimStart('/'),
                QueryString = query.Count == 0 ? string.Empty
                    : "?" + string.Join("&", query.Select(q => Uri.EscapeDataString(q.Key) + "=" + Uri.EscapeDataString(q.Value))),
                Headers = new HeaderDictionary()
            };
            request.Headers.Host = outer.Request.Host.Value;
            foreach (var header in outer.Request.Headers)
                if (ForwardedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase) || header.Key.StartsWith("X-OASIS-", StringComparison.OrdinalIgnoreCase))
                    request.Headers[header.Key] = header.Value;

            byte[] body = string.IsNullOrWhiteSpace(bodyJson) ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(bodyJson);
            request.Body = new MemoryStream(body);
            if (body.Length > 0)
            {
                request.Headers.ContentType = "application/json";
                request.Headers.ContentLength = body.Length;
            }
            if (upload != null)
            {
                var multipart = new RestMultipartStream(upload);
                request.Body = multipart;
                request.Headers.ContentType = multipart.ContentType;
            }

            var remote = outer.Connection.RemoteIpAddress;
            var local = outer.Connection.LocalIpAddress;
            // The inner request must not see the outer request's ambient state (scoped services, usage execution).
            using (ExecutionContext.SuppressFlow())
                return Task.Run(() => RunAsync(request, body.Length > 0 || upload != null, remote, local, cancellation), CancellationToken.None);
        }

        private async Task<RestOperationResult> RunAsync(HttpRequestFeature request, bool hasBody,
            System.Net.IPAddress? remote, System.Net.IPAddress? local, CancellationToken cancellation)
        {
            using var scope = _scopes.CreateScope();
            var features = new FeatureCollection();
            var response = new MemoryStream();
            features.Set<IHttpRequestFeature>(request);
            features.Set<IHttpResponseFeature>(new HttpResponseFeature());
            features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(response));
            features.Set<IHttpRequestBodyDetectionFeature>(new BodyDetection(hasBody));
            if (request.Body is RestMultipartStream limited)
                features.Set<IHttpMaxRequestBodySizeFeature>(limited);
            var context = new DefaultHttpContext(features) { RequestServices = scope.ServiceProvider };
            context.Connection.RemoteIpAddress = remote;
            context.Connection.LocalIpAddress = local;
            context.RequestAborted = cancellation;

            _accessor.HttpContext = context;
            await _pipeline!(context);
            await context.Response.BodyWriter.FlushAsync(cancellation);

            return new RestOperationResult(context.Response.StatusCode, context.Response.ContentType ?? string.Empty,
                Encoding.UTF8.GetString(response.ToArray()));
        }

        private sealed record BodyDetection(bool CanHaveBody) : IHttpRequestBodyDetectionFeature;

        /// <summary>Reads a JSON object of values, as GraphQL arguments carry path and query values.</summary>
        public static Dictionary<string, string> ReadValues(string? json)
        {
            var values = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(json))
                return values;
            using var document = JsonDocument.Parse(json);
            foreach (var property in document.RootElement.EnumerateObject())
                values[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString()! : property.Value.GetRawText();
            return values;
        }
    }
}
