using System;
using System.Globalization;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

internal static class SqliteCqlTypeFragmentId
{
    private const string Hex="0123456789abcdef";
    internal static string Expression(string root,string key,Func<object,string> bind)
    {
        if(bind==null)throw new ArgumentNullException(nameof(bind));
        CosmicTypeFragmentIdentity.Create(new Guid("00000000-0000-0000-0000-000000000001"),key);
        return NativeKeyExpression(root,bind(key));
    }

    // keySql is an internal parameter/column from a frozen, Core-validated part
    // declaration, never caller SQL. Both scalar rendering and source proof use
    // this one exact SQL identity owner; classic split IDs are untouched.
    internal static string NativeKeyExpression(string root,string keySql)
    {
        if(string.IsNullOrWhiteSpace(root)||string.IsNullOrWhiteSpace(keySql))
            throw new ArgumentException("Native root and validated key expressions are required.");
        var digits="lower(replace(("+root+"),'-',''))";
        var terms=Enumerable.Range(1,32).Select(index=>{
            var position=index.ToString(CultureInfo.InvariantCulture);
            return "substr('"+Hex+"',((instr('"+Hex+"',substr("+digits+","+position+",1))-1+instr('"+Hex+"',substr(("+keySql+"),"+position+",1))-1)%16)+1,1)";
        });
        var mapped="("+string.Join("||",terms)+")";
        var normalized="CASE WHEN "+mapped+"='00000000000000000000000000000000' THEN ("+keySql+") ELSE "+mapped+" END";
        return "(SELECT substr(__cosmic_tpt_n,1,8)||'-'||substr(__cosmic_tpt_n,9,4)||'-'||substr(__cosmic_tpt_n,13,4)||'-'||substr(__cosmic_tpt_n,17,4)||'-'||substr(__cosmic_tpt_n,21,12) FROM (SELECT CASE WHEN ("+SqliteCqlGuid.TextDomain("("+root+")")+") AND "+digits+"<>'00000000000000000000000000000000' THEN "+normalized+" ELSE NULL END AS __cosmic_tpt_n))";
    }
}