using System.Text.Json;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;

public sealed record PlacesGraphQlResult(bool IsError, bool IsWarning, string Message, string Json)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    internal static PlacesGraphQlResult From<T>(OASISResult<T> result)
        => new(result.IsError, result.IsWarning, result.Message, JsonSerializer.Serialize(result.Result, Options));
}
