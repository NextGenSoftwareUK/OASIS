using HotChocolate.Types;
using NextGenSoftware.OASIS.Web9.Core.Models;

namespace NextGenSoftware.OASIS.Web10.WebAPI.GraphQL.Types
{
    /// <summary>
    /// One layer of the unified status. baseUrl stays in the schema so existing documents still validate, and is always null.
    /// </summary>
    public class LayerStatusType : ObjectType<LayerStatus>
    {
        protected override void Configure(IObjectTypeDescriptor<LayerStatus> descriptor)
        {
            descriptor.Description("The live status of a single OASIS layer (WEB4-WEB8), as observed by an HTTP probe.");
            descriptor.Field("baseUrl").Type<StringType>().Resolve(_ => (string)null).Deprecated("No longer returned: always null.").Description("Not returned.");
            descriptor.Field(f => f.Error).Description("\"Not reachable.\" if the probe failed; null otherwise.");
            descriptor.Field(f => f.Metrics).Description("Layer metrics. Currently empty: the routes they come from need a signed-in avatar.");
        }
    }
}
