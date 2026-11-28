using System;
using System.Globalization;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

// Exact SQL counterpart of CosmicTypeFragmentIdentity.Create; no GUID byte-order
// conversion, hashing, managed UDF, recursive query, or classic split-ID change.
internal static class SqliteCqlTypeFragmentId
{
    private const string Hex = "0123456789abcdef";
    internal static string Expression(string root, string key, Func<object,string> bind)
    {
        if (string.IsNullOrWhiteSpace(root) || bind == null) throw new ArgumentException("A native root expression and parameter owner are required.");
        // The Core contract validates the frozen key; never interpolate it as SQL.
        CosmicTypeFragmentIdentity.Create(new Guid("00000000-0000-0000-0000-000000000001"),key);
        var digits = "lower(replace((" + root + "),'-',''))";
        var terms = Enumerable.Range(0,32).Select(index =>
            "substr('" + Hex + "',((instr('" + Hex + "',substr(" + digits + ","
            + (index+1).ToString(CultureInfo.InvariantCulture) + ",1))-1+"
            + Hex.IndexOf(key[index]).ToString(CultureInfo.InvariantCulture) + ")%16)+1,1)");
        var mapped = "(" + string.Join("||",terms) + ")";
        // Empty root is outside Core's domain. The sole nonempty root mapping to
        // zero uses the otherwise unused key output, exactly as the Core owner.
        var replacement = bind(key);
        var remapped = "CASE WHEN " + mapped + "='00000000000000000000000000000000' THEN " + replacement + " ELSE " + mapped + " END";
        return "(SELECT substr(__cosmic_tpt_n,1,8)||'-'||substr(__cosmic_tpt_n,9,4)||'-'||substr(__cosmic_tpt_n,13,4)||'-'||substr(__cosmic_tpt_n,17,4)||'-'||substr(__cosmic_tpt_n,21,12) FROM (SELECT CASE WHEN ("
            + SqliteCqlGuid.TextDomain("("+root+")") + ") AND " + digits + "<>'00000000000000000000000000000000' THEN "
            + remapped + " ELSE NULL END AS __cosmic_tpt_n))";
    }
}