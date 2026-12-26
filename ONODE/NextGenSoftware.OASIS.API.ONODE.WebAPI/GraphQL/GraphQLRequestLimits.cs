using HotChocolate.Execution.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL
{
    /// <summary>
    /// Explicit WEB4 GraphQL request limits, so they do not depend on Hot Chocolate's defaults: selection depth outside
    /// introspection, the parser's field count (aliases included), node and token counts, the cost analyser, and no request
    /// batching, so one HTTP request carries one operation for the per-IP rate limiter.
    /// </summary>
    public static class GraphQLRequestLimits
    {
        public const int MaxExecutionDepth = 16;
        public const int MaxFields = 512;
        public const int MaxNodes = 20000;
        public const int MaxTokens = 40000;
        public const double MaxFieldCost = 1000;
        public const double MaxTypeCost = 1000;

        public static IRequestExecutorBuilder AddWeb4RequestLimits(this IRequestExecutorBuilder builder) => builder
            .AddMaxExecutionDepthRule(MaxExecutionDepth, skipIntrospectionFields: true)
            .ModifyParserOptions(o =>
            {
                o.MaxAllowedFields = MaxFields;
                o.MaxAllowedNodes = MaxNodes;
                o.MaxAllowedTokens = MaxTokens;
            })
            .ModifyCostOptions(o =>
            {
                o.EnforceCostLimits = true;
                o.MaxFieldCost = MaxFieldCost;
                o.MaxTypeCost = MaxTypeCost;
            })
            .ModifyServerOptions(o => o.Batching = HotChocolate.AspNetCore.AllowedBatching.None);
    }
}
