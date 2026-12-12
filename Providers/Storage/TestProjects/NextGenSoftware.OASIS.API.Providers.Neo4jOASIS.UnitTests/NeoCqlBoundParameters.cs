using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.UnitTests;

/// <summary>Entity-stage values are bound through the shared CQL translator (ad4bb95be1), so their
/// parameter names are positional. Tests find each one at its fixed place in the generated Cypher and
/// check the bound value, which also proves the value is a parameter and not inlined text.</summary>
internal static class NeoCqlBoundParameters
{
    internal const string EntityOffset = @"SKIP (\$\w+) LIMIT \$\w+ WITH collect\(\{h:h,p:p\}\) AS candidates";
    internal const string EntityTake = @"SKIP \$\w+ LIMIT (\$\w+) WITH collect\(\{h:h,p:p\}\) AS candidates";
    internal const string EntityWorkBound = @"entityLimit OR entityWork>(\$\w+) AS entityLimit";
    internal const string EntityOutputTake = @"item IN selected\[\.\.(\$\w+)\]";
    internal const string EntityProjectionBytes = @"\)>(\$\w+) AS payloadLimit";

    internal static object Value((string Text, IReadOnlyDictionary<string, object> Parameters) command, string pattern)
    {
        var match = Regex.Match(command.Text, pattern);
        Assert.IsTrue(match.Success, "Generated Cypher has no bound value at: " + pattern);
        var name = match.Groups[1].Value.TrimStart('$');
        Assert.IsTrue(command.Parameters.ContainsKey(name), "Placeholder $" + name + " is not bound.");
        return command.Parameters[name];
    }

    internal static object Value(NeoCqlCompositionCommand command, string pattern)
        => Value((command.Text, (IReadOnlyDictionary<string, object>)command.Parameters), pattern);

    internal static bool Has((string Text, IReadOnlyDictionary<string, object> Parameters) command, string pattern)
        => Regex.IsMatch(command.Text, pattern);
}
