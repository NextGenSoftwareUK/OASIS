using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HotChocolate.Language;
using HotChocolate.Types;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    /// <summary>
    /// A generated operation is metered exactly once, as the REST route it runs. The outer gRPC/GraphQL request that
    /// only carries generated operations therefore skips the host's metering middleware. Anything else, including a
    /// GraphQL request that mixes in a hand-written field or cannot be classified, is metered as before.
    /// </summary>
    public static class RestOperationMetering
    {
        private static readonly object CarrierKey = new();
        private const int InspectionLimit = 1024 * 1024;
        private static readonly Regex GeneratedRpc = new(@"^/oasis\.web\d+\.rest\.Rest\w+Service/\w+$", RegexOptions.Compiled);

        // (operation type, field name) of every generated field, read from the generated type extensions.
        private static readonly Lazy<HashSet<(string, string)>> GeneratedFields = new(() => typeof(RestOperationMetering).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("NextGenSoftware.OASIS.API.RestTransport.", StringComparison.Ordinal) == true)
            .SelectMany(t => t.GetCustomAttributes<ExtendObjectTypeAttribute>()
                .SelectMany(root => t.GetMethods()
                    .Select(m => m.GetCustomAttribute<HotChocolate.GraphQLNameAttribute>())
                    .Where(name => name != null)
                    .Select(name => (root.Name!, name!.Name))))
            .ToHashSet());

        /// <summary>Wraps the host's metering middleware. Where the transport is off, the pipeline is unchanged.</summary>
        public static IApplicationBuilder UseMeteringExceptGeneratedCarriers(this IApplicationBuilder app, Action<IApplicationBuilder> metering)
        {
            if (!RestOperationRegistration.Enabled)
            {
                metering(app);
                return app;
            }

            app.Use(async (context, next) =>
            {
                if (await IsCarrierAsync(context))
                    context.Items[CarrierKey] = true;
                await next();
            });
            return app.UseWhen(context => !context.Items.ContainsKey(CarrierKey), metering);
        }

        public static async Task<bool> IsCarrierAsync(HttpContext context)
        {
            var request = context.Request;
            if (GeneratedRpc.IsMatch(request.Path.Value ?? string.Empty))
                return true;

            if (!HttpMethods.IsPost(request.Method) || context.WebSockets.IsWebSocketRequest || request.QueryString.HasValue ||
                !string.Equals(request.Path.Value?.TrimEnd('/'), "/graphql", StringComparison.OrdinalIgnoreCase) ||
                request.ContentLength is not (> 0 and <= InspectionLimit) || request.Headers.ContainsKey("Content-Encoding") ||
                request.ContentType?.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) != true)
                return false;

            request.EnableBuffering();
            try
            {
                using var body = await JsonDocument.ParseAsync(request.Body, cancellationToken: context.RequestAborted);
                if (body.RootElement.ValueKind != JsonValueKind.Object)
                    return false;
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in body.RootElement.EnumerateObject())
                    if (property.Name is not ("query" or "operationName" or "variables") || !names.Add(property.Name))
                        return false;
                return body.RootElement.TryGetProperty("query", out var query) && query.ValueKind == JsonValueKind.String &&
                       SelectsOnlyGeneratedFields(query.GetString()!);
            }
            catch (JsonException)
            {
                return false;
            }
            finally
            {
                request.Body.Position = 0;
            }
        }

        /// <summary>True when every root field of every operation in the document is a generated one.</summary>
        public static bool SelectsOnlyGeneratedFields(string query)
        {
            DocumentNode document;
            try
            {
                document = Utf8GraphQLParser.Parse(query);
            }
            catch (SyntaxException)
            {
                return false;
            }

            // A fragment spread at the root is not followed: such a request is simply metered.
            var operations = document.Definitions.OfType<OperationDefinitionNode>().ToList();
            return operations.Count > 0 && operations.All(operation =>
                operation.SelectionSet.Selections.All(selection => selection is FieldNode field &&
                    GeneratedFields.Value.Contains((operation.Operation.ToString(), field.Name.Value))));
        }
    }
}
