using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using Oracle.ManagedDataAccess.Client;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS;

/// <summary>One bound native Oracle selection: predicates, ordering and paging all run in the database.</summary>
public sealed class OracleCqlStatement
{
    public string Sql { get; }
    public ReadOnlyCollection<Guid> Values { get; }
    public ReadOnlyCollection<string> TextValues { get; }
    public ReadOnlyCollection<decimal> NumberValues { get; }
    public int Skip { get; }
    public int? Take { get; }
    internal OracleCqlStatement(string predicate,string orderBy,Guid[] values,string[] textValues,decimal[] numberValues,int skip,int? take)
    {
        Sql="SELECT ID,DATA_JSON,HOLON_TYPE,IS_DELETED,PARENT_HOLON_ID FROM OASIS_HOLONS WHERE IS_DELETED=0 AND ("+
            predicate+") ORDER BY "+orderBy+" OFFSET :cqlskip ROWS"+(take==null?"":" FETCH NEXT :cqltake ROWS ONLY");
        Values=Array.AsReadOnly((Guid[])values.Clone());
        TextValues=Array.AsReadOnly((string[])textValues.Clone());
        NumberValues=Array.AsReadOnly((decimal[])numberValues.Clone());
        Skip=skip;Take=take;
    }
    /// <summary>Bind the captured statement through the same owner in execution and native probes.</summary>
    public void BindParameters(OracleCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if(!command.BindByName||command.Parameters.Count!=0)
            throw new ArgumentException("A fresh command with explicit named binding is required.");
        for(var index=0;index<Values.Count;index++)
            command.Parameters.Add("cql"+index,OracleDbType.Raw,16).Value=Values[index].ToByteArray();
        for(var index=0;index<TextValues.Count;index++)
        {
            // NULL VARCHAR2 denotes an empty JSON string in Oracle PASSING and an empty suffix in '1'||:text.
            var value=TextValues[index];
            command.Parameters.Add("cqltext"+index,OracleDbType.Varchar2,4000).Value=value.Length==0?DBNull.Value:value;
        }
        for(var index=0;index<NumberValues.Count;index++)
            command.Parameters.Add("cqlnum"+index,OracleDbType.Decimal).Value=NumberValues[index];
        command.Parameters.Add("cqlskip",OracleDbType.Int32).Value=Skip;
        if(Take!=null)command.Parameters.Add("cqltake",OracleDbType.Int32).Value=Take.Value;
    }
}

/// <summary>Compile admitted CQL to one Oracle SQL statement. Every leaf is a strict boolean: JSON_EXISTS path filters
/// (typed, never true for a missing or wrong-typed value) or CASE tests over a "1"-prefixed string key, which keeps the
/// empty string distinct from NULL in Oracle. Strings compare in Oracle's binary (UTF-8 byte) order.</summary>
public static class OracleCqlCompiler
{
    private static readonly CosmicQueryComparisonOperator[] AllComparisons=(CosmicQueryComparisonOperator[])Enum.GetValues(typeof(CosmicQueryComparisonOperator));
    private static readonly CosmicQueryComparisonOperator[] Equality={CosmicQueryComparisonOperator.Equal,CosmicQueryComparisonOperator.NotEqual};
    private static readonly CosmicQueryStringOperator[] AllStringOperations=
        {CosmicQueryStringOperator.Contains,CosmicQueryStringOperator.StartsWith,CosmicQueryStringOperator.EndsWith};

    public static CosmicQueryCapabilities Capabilities { get; }=new(
        CosmicQueryFeatures.BooleanConstant|CosmicQueryFeatures.Membership|CosmicQueryFeatures.And|CosmicQueryFeatures.Or|CosmicQueryFeatures.Not|
        CosmicQueryFeatures.Paging|CosmicQueryFeatures.Ordering|CosmicQueryFeatures.Metadata|
        CosmicQueryFeatures.StringContains|CosmicQueryFeatures.StringStartsWith|CosmicQueryFeatures.StringEndsWith,
        new[]{
            new CosmicQueryFieldCapability("Id",typeof(Guid),Equality,Array.Empty<CosmicQueryStringOperator>(),supportsOrdering:true),
            new CosmicQueryFieldCapability("Name",typeof(string),AllComparisons,AllStringOperations,supportsOrdering:true),
            new CosmicQueryFieldCapability("Description",typeof(string),AllComparisons,AllStringOperations,supportsOrdering:true)
        },new[]{
            new CosmicQueryMetadataCapability(typeof(string),AllComparisons,AllStringOperations),
            new CosmicQueryMetadataCapability(typeof(long),AllComparisons),
            new CosmicQueryMetadataCapability(typeof(bool),Equality)
        });

    // The GUID "D" text of a RAW(16) written by Guid.ToByteArray (little-endian first three groups), for ordinal Id order.
    private const string GuidText="(SUBSTR(RAWTOHEX(ID),7,2)||SUBSTR(RAWTOHEX(ID),5,2)||SUBSTR(RAWTOHEX(ID),3,2)||SUBSTR(RAWTOHEX(ID),1,2)||"+
        "SUBSTR(RAWTOHEX(ID),11,2)||SUBSTR(RAWTOHEX(ID),9,2)||SUBSTR(RAWTOHEX(ID),15,2)||SUBSTR(RAWTOHEX(ID),13,2)||SUBSTR(RAWTOHEX(ID),17,16))";

    public static OASISResult<OracleCqlStatement> Compile<T>(CosmicQuery<T> query) where T:IHolon
    {
        try
        {
            if(query==null)return Error("CQL_PLAN_INVALID","A captured query is required.");
            var admitted=Capabilities.Admit(query);
            if(admitted.IsError)return Error(admitted.ErrorCode,admitted.Message);
            if(query.ReadAccess?.Authority!=ProviderType.OracleDBOASIS)
                return Error("CQL_ACCESS_INVALID","This Oracle profile requires a complete server-authorized Oracle record catalogue.");
            var values=new List<Guid>();var texts=new List<string>();var numbers=new List<decimal>();
            void Budget(){if(values.Count+texts.Count+numbers.Count>=512)throw new ArgumentException("The bounded query exceeds 512 native parameters.");}
            string Bind(CosmicQueryLiteral literal)
            {
                if(literal.Kind!=CosmicQueryScalarKind.Guid||literal.Value is not Guid value)
                    throw new ArgumentException("Oracle RAW identity predicates require GUID literals.");
                Budget();var name=":cql"+values.Count;values.Add(value);return name;
            }
            string Text(string value)
            {
                if(value.Contains('\0')||Encoding.UTF8.GetByteCount(value)>4000)
                    throw new ArgumentException("Oracle content values require NUL-free strings of at most 4000 UTF-8 bytes.");
                Budget();var name=":cqltext"+texts.Count;texts.Add(value);return name;
            }
            string Number(long value){Budget();var name=":cqlnum"+numbers.Count;numbers.Add(value);return name;}
            string[] Segments(CosmicQueryPath path)
            {
                var segments=path.IsMetadata?new[]{"MetaData"}.Concat(path.Segments).ToArray():path.Segments.ToArray();
                if(segments.Any(segment=>segment.Contains('\0')))throw new ArgumentException("Oracle metadata keys cannot contain NUL.");
                return segments;
            }
            // Oracle requires a literal JSON path: each member is JSON-encoded, then SQL-escaped; values stay binds.
            string PathOf(string[] segments)=>"$"+string.Concat(segments.Select(segment=>"."+Newtonsoft.Json.JsonConvert.SerializeObject(segment)));
            string Exists(CosmicQueryPath path,string type,string? condition,string? passing)
            {
                var segments=Segments(path);var current="@";var guards=new List<string>{"@.type() == \"object\""};
                for(var index=0;index<segments.Length;index++)
                {
                    current+="."+Newtonsoft.Json.JsonConvert.SerializeObject(segments[index]);
                    if(index+1<segments.Length)guards.Add(current+".type() == \"object\"");
                }
                guards.Add(current+".type() == \""+type+"\"");
                if(condition!=null)guards.Add(condition.Replace("@@",current));
                var filter="$?("+string.Join(" && ",guards)+")";
                if(Encoding.UTF8.GetByteCount(filter)>4000)throw new ArgumentException("The encoded Oracle JSON path exceeds 4000 UTF-8 bytes.");
                return "JSON_EXISTS(DATA_JSON, '"+filter.Replace("'","''")+"'"+(passing==null?"":" PASSING "+passing+" AS \"v\"")+" ERROR ON ERROR)";
            }
            // "1"||value for strings, NULL otherwise; CASE evaluates JSON_VALUE only for string leaves.
            string Key(CosmicQueryPath path)=>"(CASE WHEN "+Exists(path,"string",null,null)+" THEN '1'||JSON_VALUE(DATA_JSON, '"+
                PathOf(Segments(path)).Replace("'","''")+"' RETURNING VARCHAR2(4000) ERROR ON ERROR) END)";
            string Strict(string condition)=>"(CASE WHEN "+condition+" THEN 1 ELSE 0 END = 1)";
            string Like(string value)=>value.Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_");
            string Symbol(CosmicQueryComparisonOperator operation)=>operation switch
            {
                CosmicQueryComparisonOperator.GreaterThan=>">",CosmicQueryComparisonOperator.GreaterThanOrEqual=>">=",
                CosmicQueryComparisonOperator.LessThan=>"<",CosmicQueryComparisonOperator.LessThanOrEqual=>"<=",
                CosmicQueryComparisonOperator.Equal=>"==",CosmicQueryComparisonOperator.NotEqual=>"!=",
                _=>throw new ArgumentException("Unknown CQL comparison operator.")
            };
            string StringComparison(CosmicQueryComparison comparison)
            {
                var value=(string)comparison.Literal.Value;
                switch(comparison.Operator)
                {
                    case CosmicQueryComparisonOperator.Equal:return Exists(comparison.Path,"string","@@ == $v",Text(value));
                    // CLR string inequality is the complement of equality (null and absent are unequal).
                    case CosmicQueryComparisonOperator.NotEqual:return "(NOT "+Exists(comparison.Path,"string","@@ == $v",Text(value))+")";
                    default:return Strict(Key(comparison.Path)+" "+Symbol(comparison.Operator)+" ('1'||"+Text(value)+")");
                }
            }
            string StringMatch(CosmicQueryStringMatch match)
            {
                if(match.Operator==CosmicQueryStringOperator.Contains)return Exists(match.Path,"string","@@ has substring $v",Text(match.Value));
                var pattern=match.Operator switch
                {
                    CosmicQueryStringOperator.StartsWith=>"('1'||"+Text(Like(match.Value))+"||'%')",
                    CosmicQueryStringOperator.EndsWith=>"('1%'||"+Text(Like(match.Value))+")",
                    _=>throw new ArgumentException("Unknown CQL string operator.")
                };
                return Strict(Key(match.Path)+" LIKE "+pattern+" ESCAPE '\\'");
            }
            string Int64Comparison(CosmicQueryComparison comparison)
            {
                // An integral JSON number; doubles and numeric strings never match a long path.
                var test="@@ == @@.floor() && @@ "+Symbol(comparison.Operator)+" $v";
                return Exists(comparison.Path,"number",test,Number((long)comparison.Literal.Value));
            }
            string BooleanComparison(CosmicQueryComparison comparison)
            {
                var wanted=(bool)comparison.Literal.Value^(comparison.Operator==CosmicQueryComparisonOperator.NotEqual);
                return Exists(comparison.Path,"boolean","@@ == "+(wanted?"true":"false"),null);
            }
            string Predicate(CosmicQueryPredicate predicate)=>predicate switch
            {
                CosmicQueryBoolean boolean=>boolean.Value?"1=1":"1=0",
                CosmicQueryLogical logical=>"("+Predicate(logical.Left)+(logical.IsAnd?" AND ":" OR ")+Predicate(logical.Right)+")",
                CosmicQueryNot not=>"(NOT "+Predicate(not.Operand)+")",
                CosmicQueryComparison comparison when comparison.Literal.Kind==CosmicQueryScalarKind.Null
                    =>throw new ArgumentException("Oracle CQL null literals are not admitted."),
                CosmicQueryComparison comparison when comparison.Path.ValueType==typeof(string)=>StringComparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata&&comparison.Path.ValueType==typeof(long)=>Int64Comparison(comparison),
                CosmicQueryComparison comparison when comparison.Path.IsMetadata&&comparison.Path.ValueType==typeof(bool)=>BooleanComparison(comparison),
                CosmicQueryStringMatch match=>StringMatch(match),
                CosmicQueryComparison comparison=>(comparison.Operator==CosmicQueryComparisonOperator.NotEqual?"ID<>":"ID=")+Bind(comparison.Literal),
                CosmicQueryMembership membership=>membership.Values.Count==0?"1=0":"ID IN ("+string.Join(",",membership.Values.Select(Bind))+")",
                _=>throw new ArgumentException("Only admitted Oracle native predicates are supported.")
            };
            var sql=string.Join(" AND ",query.Predicates.Select(Predicate).Select(part=>"("+part+")"));
            var orders=new List<string>();
            foreach(var ordering in query.Orderings)
            {
                if(ordering.Path.IsMetadata)throw new ArgumentException("Oracle CQL orders by declared fields only.");
                // NULL sorts first ascending (CLR order); the "1" prefix keeps "" after NULL.
                var key=ordering.Path.Segments.Single()=="Id"?GuidText:Key(ordering.Path);
                orders.Add(key+(ordering.Descending?" DESC NULLS LAST":" ASC NULLS FIRST"));
            }
            orders.Add(GuidText+" ASC");
            return new(new OracleCqlStatement(sql.Length==0?"1=1":sql,string.Join(", ",orders),values.ToArray(),texts.ToArray(),numbers.ToArray(),query.Offset,query.Limit));
        }
        catch(ArgumentException error){return Error("CQL_CAPABILITY_UNSUPPORTED",error.Message);}
    }
    private static OASISResult<OracleCqlStatement> Error(string code,string message)
        =>new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message};
}
