using System.Text.Json;
using NextGenSoftware.OASIS.API.Providers.GOMapOASIS;

if (args.Length != 1 || !Guid.TryParseExact(args[0], "D", out var owner) || owner == Guid.Empty)
    throw new InvalidOperationException("The owned route catalogue requires its exact source owner.");

var ids = new[] { "west-north", "north-east", "east-west" }
    .Select(route => GOMapRouteQuerySource.LogicalId(owner, route))
    .ToArray();
Console.WriteLine(JsonSerializer.Serialize(ids));
