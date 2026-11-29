using System;
using System.Collections.Generic;
using System.Linq;
using HotChocolate.Language;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;

/// <summary>Identifies operations whose root selections can only reach the external places catalogue.</summary>
public static class GraphQlPlacesCatalogueOperation
{
    // A persisted or batched request can resolve a different document or operation
    // through the server's GraphQL transport. Only a single inline request is classified here.
    public static bool IsCatalogueOnly(IReadOnlyList<GraphQLRequest> requests)
    {
        if (requests.Count != 1)
            return false;

        var request = requests[0];
        return request.DocumentId is null && request.DocumentHash is null && request.Extensions is null
            && request.Document is { } document && IsCatalogueOnly(document, request.OperationName);
    }

    public static bool IsCatalogueOnly(DocumentNode document, string? operationName)
    {
        var selected = document.Definitions.OfType<OperationDefinitionNode>()
            .Where(operation => operationName is null || operation.Name?.Value == operationName)
            .Take(2).ToArray();
        if (selected.Length != 1 || selected[0].Operation != OperationType.Query)
            return false;

        var fragments = new Dictionary<string, SelectionSetNode>(StringComparer.Ordinal);
        foreach (var fragment in document.Definitions.OfType<FragmentDefinitionNode>())
            if (!fragments.TryAdd(fragment.Name.Value, fragment.SelectionSet))
                return false;

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<SelectionSetNode>();
        pending.Push(selected[0].SelectionSet);
        var hasCatalogueField = false;
        while (pending.TryPop(out var selections))
        {
            foreach (var selection in selections.Selections)
            {
                switch (selection)
                {
                    case FieldNode field when field.Name.Value == "placesNearby":
                        hasCatalogueField = true;
                        break;
                    case InlineFragmentNode fragment:
                        pending.Push(fragment.SelectionSet);
                        break;
                    case FragmentSpreadNode spread when fragments.TryGetValue(spread.Name.Value, out var spreadSelections):
                        if (visited.Add(spread.Name.Value))
                            pending.Push(spreadSelections);
                        break;
                    default:
                        return false;
                }
            }
        }

        return hasCatalogueField;
    }
}
