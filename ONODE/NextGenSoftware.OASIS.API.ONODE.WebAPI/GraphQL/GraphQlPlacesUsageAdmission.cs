using System;
using System.Collections.Generic;
using System.IO.Pipelines;
using System.Text.Json;
using System.Threading.Tasks;
using HotChocolate.AspNetCore.Parsers;
using IRequestExecutorProvider = HotChocolate.Execution.IRequestExecutorProvider;
using HotChocolate.Language;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;

/// <summary>Shares a server-classified operation between usage reservation and prepared storage admission.</summary>
public sealed class GraphQlPlacesUsageAdmission
{
    private static readonly object CatalogueOnly = new();
    private const int InspectionLimit = 32 * 1024;
    private readonly RequestDelegate next;

    public GraphQlPlacesUsageAdmission(RequestDelegate next) => this.next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (context.User.Identity?.IsAuthenticated == true &&
            HttpMethods.IsPost(request.Method) &&
            string.Equals(request.Path.Value?.TrimEnd('/'), "/graphql", StringComparison.OrdinalIgnoreCase) &&
            !request.QueryString.HasValue && request.ContentLength is > 0 and <= InspectionLimit &&
            !request.Headers.ContainsKey(HeaderNames.ContentEncoding) &&
            MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) &&
            string.Equals(contentType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            request.EnableBuffering(InspectionLimit);
            if (await HasInlineEnvelope(request))
                await ClassifyAsync(context);
        }

        await next(context);
    }

    private static async Task<bool> HasInlineEnvelope(HttpRequest request)
    {
        try
        {
            using var json = await JsonDocument.ParseAsync(request.Body, cancellationToken: request.HttpContext.RequestAborted);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            var properties = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in json.RootElement.EnumerateObject())
                if (property.Name is not ("query" or "operationName" or "variables") || !properties.Add(property.Name))
                    return false;

            return properties.Contains("query");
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

    private static async Task ClassifyAsync(HttpContext context)
    {
        var request = context.Request;
        var body = PipeReader.Create(request.Body, new StreamPipeReaderOptions(leaveOpen: true));
            try
            {
                var executorProvider = context.RequestServices.GetRequiredService<IRequestExecutorProvider>();
                var executor = await executorProvider.GetExecutorAsync(cancellationToken: context.RequestAborted);
                var parser = executor.Schema.Services.GetRequiredService<IHttpRequestParser>();
                var requests = await parser.ParseRequestAsync(body, false, context.RequestAborted);
                try
                {
                    if (GraphQlPlacesCatalogueOperation.IsCatalogueOnly(requests))
                        context.Items[CatalogueOnly] = true;
                }
                finally
                {
                    foreach (var parsed in requests)
                        parsed.Dispose();
                }
            }
            catch (Exception error) when (error is SyntaxException or InvalidGraphQLRequestException)
            {
                // Leave GraphQL's configured policy and request error handling in charge.
            }
            finally
            {
                await body.CompleteAsync();
                request.Body.Position = 0;
            }
    }

    internal static bool RequiresPreparedStorage(HttpContext context) => !context.Items.ContainsKey(CatalogueOnly);

    internal static UsageEndpointPolicy? SelectUsagePolicy(HttpContext context, UsageEndpointPolicy? storagePolicy)
    {
        if (storagePolicy is null || RequiresPreparedStorage(context))
            return storagePolicy;

        return new UsageEndpointPolicy
        {
            UsesGraphQlResponseEnvelope = true,
            MeterCategory = storagePolicy.MeterCategory,
            ReservedUnits = storagePolicy.ReservedUnits,
            FixedCostUsd = storagePolicy.FixedCostUsd,
            EstimatedCostUsd = storagePolicy.FixedCostUsd,
            PricingCatalogueVersion = storagePolicy.PricingCatalogueVersion
        };
    }
}
