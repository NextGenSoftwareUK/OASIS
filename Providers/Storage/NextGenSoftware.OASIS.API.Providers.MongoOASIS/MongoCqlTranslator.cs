using System;
using System.Collections.Generic;
using System.Linq;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

// BSON expressions only: user strings are literal values, never field/expression fragments.
internal sealed partial class MongoCqlTranslator
{
    private int nodes;
    private BsonDocument CompileRootPredicates<T>(CosmicQuery<T> query, BsonArray localPredicates) where T:Core.Interfaces.IHolon
        => CompileRootPredicatesCore(query, false, localPredicates);

    private static bool HasRelationships(CosmicQueryPredicate predicate)
        => CosmicScalarCapabilities.HasAllChildren(new[] { predicate }) || CosmicScalarCapabilities.HasAllDescendants(new[] { predicate });

    private static bool NeedsComposedSource(CosmicQueryPredicate predicate)
        => predicate is CosmicQueryAnyChild child ? HasRelationships(child.Predicate)
            : predicate is CosmicQueryAnyDescendant descendant ? HasRelationships(descendant.Predicate)
            : HasRelationships(predicate);

    // Only expressions whose complete meaning is local to the root may move.
    // In particular, never split an OR/NOT containing a relationship or access walk.
    private static bool IsRootLocal(CosmicQueryPredicate predicate) => predicate switch
    {
        CosmicQueryLogical logical => IsRootLocal(logical.Left) && IsRootLocal(logical.Right),
        CosmicQueryNot not => IsRootLocal(not.Operand),
        CosmicQueryBoolean or CosmicQueryFieldComparison or CosmicQueryMetadataTest or
            CosmicQueryComparison or CosmicQueryMembership or CosmicQueryStringMatch or CosmicQueryStringLength => true,
        _ => false
    };

    private BsonDocument CompileRootPredicatesCore<T>(CosmicQuery<T> query, bool omitRelationships, BsonArray localPredicates = null) where T:Core.Interfaces.IHolon
    {
        var admitted=MongoCqlContract.Capabilities.Admit(query);
        if(admitted.IsError)throw new NotSupportedException(admitted.Message);
        var included=query.Predicates.Where(predicate=>predicate is not CosmicQueryAnyChild && predicate is not CosmicQueryAnyDescendant
            && (!omitRelationships || !HasRelationships(predicate))).ToArray();
        var predicates=included.Select(predicate=> {
                var translated = Translate(predicate,0);
                if (localPredicates != null && IsRootLocal(predicate)) localPredicates.Add(translated);
                return translated;
            }).ToArray();
        var expression=predicates.Length==0?Literal(true):Op("$and",predicates);
        var filter=new BsonDocument("$expr",expression);
        // Every operand of the expression is wrapped ($toLower, $ifNull, $cond), so MongoDB cannot answer it from an index and
        // a point lookup by identity would read the whole collection. Top-level predicates are conjunctive, so an identity
        // equality or membership also implies this plain equality on the stored identity (written lower-case by the
        // registered string Guid serializer), which the HolonId index serves. The expression still decides the match.
        var seek=IdentitySeek(included);
        if(seek!=null)filter.Add("HolonId",seek);
        var pending=new Stack<(BsonValue Value,int Depth)>();pending.Push((filter,0));
        while(pending.Count!=0)
        {
            var entry=pending.Pop();if(entry.Depth>90)throw new MongoCqlLimitException();
            if(entry.Value is BsonDocument document)foreach(var field in document)pending.Push((field.Value,entry.Depth+1));
            else if(entry.Value is BsonArray array)foreach(var value in array)pending.Push((value,entry.Depth+1));
        }
        if(filter.ToBson().Length>1024*1024)throw new MongoCqlLimitException();
        return filter;
    }
    /// <summary>The identity values a conjunctive top-level predicate pins the row to, as an indexable HolonId condition, or null.
    /// The empty Guid is excluded: the expression treats a missing identity as empty, a plain equality would not.</summary>
    private static BsonValue IdentitySeek(IEnumerable<CosmicQueryPredicate> conjunction)
    {
        static bool IsIdentity(CosmicQueryPath path)
            =>!path.IsMetadata&&path.Segments.Count==1&&path.Segments[0]=="Id"&&path.ValueType==typeof(Guid);
        static bool Usable(CosmicQueryLiteral literal)
            =>literal.Kind==CosmicQueryScalarKind.Guid&&literal.Value is Guid value&&value!=Guid.Empty;
        foreach(var predicate in conjunction)
        {
            if(predicate is CosmicQueryComparison comparison&&comparison.Operator==CosmicQueryComparisonOperator.Equal
                &&IsIdentity(comparison.Path)&&Usable(comparison.Literal))
                return new BsonString(((Guid)comparison.Literal.Value).ToString("D"));
            if(predicate is CosmicQueryMembership membership&&IsIdentity(membership.Path)&&membership.Values.Count!=0
                &&membership.Values.All(Usable))
                return new BsonDocument("$in",new BsonArray(membership.Values.Select(value=>((Guid)value.Value).ToString("D")).Distinct()));
        }
        return null;
    }
    private static BsonDocument Literal(BsonValue value)=>new("$literal",value);
    private static BsonDocument Op(string name,params BsonValue[] values)=>new(name,new BsonArray(values));
    private static BsonDocument Type(BsonValue value)=>new("$type",value);
    private static BsonDocument Choose(BsonValue test,BsonValue yes,BsonValue no)=>Op("$cond",test,yes,no);
    private static BsonValue Constant(CosmicQueryLiteral value)=>Literal(value.Kind switch{
        CosmicQueryScalarKind.Null=>BsonNull.Value,
        CosmicQueryScalarKind.String=>new BsonString((string)value.Value),
        CosmicQueryScalarKind.Boolean=>new BsonBoolean((bool)value.Value),
        CosmicQueryScalarKind.Double=>new BsonDouble((double)value.Value),
        CosmicQueryScalarKind.Decimal=>new BsonDecimal128((decimal)value.Value),
        CosmicQueryScalarKind.Int64=>new BsonInt64(Convert.ToInt64(value.Value,System.Globalization.CultureInfo.InvariantCulture)),
        CosmicQueryScalarKind.Guid=>new BsonString(((Guid)value.Value).ToString("D")),
        CosmicQueryScalarKind.UtcDateTime=>new BsonInt64(((DateTime)value.Value).Ticks),
        _=>throw new NotSupportedException("MongoDB CQL literal type is not admitted.")});

    private static BsonValue Canonical(CosmicQueryPath path)
    {
        var name=path.Segments.Single();BsonValue value="$"+(name=="Id"?"HolonId":name);
        if(path.ValueType==typeof(Guid))
        {
            value=Op("$ifNull",value,Literal(Guid.Empty.ToString("D")));
            return new BsonDocument("$toLower",Choose(Op("$eq",value,Literal("")),Literal(Guid.Empty.ToString("D")),value));
        }
        if(path.ValueType==typeof(string))return Op("$ifNull",value,Literal(BsonNull.Value));
        return Op("$ifNull",value,Literal(path.ValueType==typeof(bool)?new BsonBoolean(name=="IsActive"):new BsonInt32(0)));
    }
    private static bool GuidMetadata(CosmicQueryPath path)=>path.IsMetadata&&(Nullable.GetUnderlyingType(path.ValueType)??path.ValueType)==typeof(Guid);
    private static BsonValue GuidOperand(BsonValue value)=>Choose(Op("$eq",Type(value),Literal("string")),new BsonDocument("$toLower",value),value);
    private static IEnumerable<BsonValue> GuidLiterals(Guid value)
    {
        yield return new BsonString(value.ToString("D"));
        yield return new BsonBinaryData(value,GuidRepresentation.Standard);
        yield return new BsonBinaryData(value,GuidRepresentation.CSharpLegacy);
    }
    internal static BsonValue GuidDomain(BsonValue value, bool allowCSharpLegacy = true)
    {
        var text=new BsonDocument("$regexMatch",new BsonDocument{{"input",value},{"regex",Literal(@"\A[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z")}});
        // BSON BinData ordering is length, subtype, unsigned bytes. These inclusive
        // ranges admit exactly 16-byte UUID subtypes already supported by our reader.
        BsonValue BinaryRange(BsonBinarySubType subtype)=>Op("$and",
            Op("$gte",value,Literal(new BsonBinaryData(new byte[16],subtype))),
            Op("$lte",value,Literal(new BsonBinaryData(Enumerable.Repeat((byte)255,16).ToArray(),subtype))));
        var binary = allowCSharpLegacy
            ? Op("$or", BinaryRange(BsonBinarySubType.UuidStandard), BinaryRange(BsonBinarySubType.UuidLegacy))
            : BinaryRange(BsonBinarySubType.UuidStandard);
        return Choose(Op("$eq",Type(value),Literal("string")),text,
            Op("$and",Op("$eq",Type(value),Literal("binData")),binary));
    }
    private static BsonValue Domain(BsonValue value,Type declared,bool metadata=false)
    {
        var type=Nullable.GetUnderlyingType(declared)??declared;
        if(metadata&&type.IsEnum)
        {
            var defined=new BsonArray(Enum.GetValues(type).Cast<object>().Select(value=>Convert.ToInt64(value)).Distinct().Select(value=>(BsonValue)new BsonInt64(value)));
            return Op("$and",Op("$in",Type(value),Literal(new BsonArray{"int","long"})),Op("$in",value,Literal(defined)));
        }
        if(metadata&&type==typeof(Guid))return GuidDomain(value);
        if(type==typeof(DateTime))return Op("$and",Op("$eq",Type(value),Literal("long")),
            Op("$gte",value,Literal(DateTime.MinValue.Ticks)),Op("$lte",value,Literal(DateTime.MaxValue.Ticks)));
        if(type==typeof(string)||type==typeof(Guid))return Op("$eq",Type(value),Literal("string"));
        if(type==typeof(double)||type==typeof(float))return Op("$and",Op("$eq",Type(value),Literal("double")),
            Op("$gte",value,Literal(-double.MaxValue)),Op("$lte",value,Literal(double.MaxValue)));
        if(type==typeof(decimal))
        {
            var numeric=Op("$in",Type(value),Literal(new BsonArray{"int","long","decimal"}));
            var bounded=Op("$and",Op("$gte",value,Literal(new BsonDecimal128(decimal.MinValue))),
                Op("$lte",value,Literal(new BsonDecimal128(decimal.MaxValue))));
            var normalized=RoundedDecimalValue(new BsonDocument("$toDecimal",value),Literal(new BsonDecimal128(1m)));
            return Choose(numeric,Choose(bounded,Op("$eq",value,normalized),Literal(false)),Literal(false));
        }
        if(type==typeof(ulong))
        {
            // BSON Decimal128 and signed integers preserve this integral domain;
            // binary64 and strings cannot supply an unsigned precision proof.
            var numeric=Op("$in",Type(value),Literal(new BsonArray{"int","long","decimal"}));
            return Choose(numeric,Op("$and",
                Op("$gte",value,Literal(new BsonDecimal128(0m))),
                Op("$lte",value,Literal(new BsonDecimal128((decimal)ulong.MaxValue))),
                Op("$eq",value,new BsonDocument("$trunc",value))),Literal(false));
        }
        if(type==typeof(bool))return Op("$eq",Type(value),Literal("bool"));
        if(type==typeof(byte)||type==typeof(sbyte)||type==typeof(short)||type==typeof(ushort)||type==typeof(uint)
            ||type==typeof(int)||type==typeof(long)||type.IsEnum)
        {
            BsonValue guard=Op("$in",Type(value),Literal(new BsonArray{"int","long"}));
            if(type!=typeof(long))
            {
                long minimum=type==typeof(byte)||type==typeof(ushort)||type==typeof(uint)?0:
                    type==typeof(sbyte)?sbyte.MinValue:type==typeof(short)?short.MinValue:int.MinValue;
                long maximum=type==typeof(byte)?byte.MaxValue:type==typeof(sbyte)?sbyte.MaxValue:
                    type==typeof(short)?short.MaxValue:type==typeof(ushort)?ushort.MaxValue:type==typeof(uint)?uint.MaxValue:int.MaxValue;
                guard=Op("$and",guard,Op("$gte",value,Literal(minimum)),Op("$lte",value,Literal(maximum)));
            }
            return guard;
        }
        throw new NotSupportedException("MongoDB CQL path type is not admitted.");
    }
    // Fragment carriers contain the native BSON record, not a synthetic metadata merge.
    private static BsonValue MetadataDocumentField(CosmicQueryPath path,string field)
        => path.Fragment==null ? "$"+field : "$__cosmicTypeFragments."+path.Fragment.Part.Name+"."+field;

    private static BsonValue Metadata(CosmicQueryPath path,Func<BsonValue,BsonValue> predicate,string prefix="cqlm")
        => Metadata(path.Segments,predicate,prefix,MetadataDocumentField(path,"MetaData"));

    private static BsonValue Metadata(IReadOnlyList<string> segments,Func<BsonValue,BsonValue> predicate,string prefix="cqlm")
        => Metadata(segments,predicate,prefix,"$MetaData");

    private static BsonValue Metadata(IReadOnlyList<string> segments,Func<BsonValue,BsonValue> predicate,string prefix,BsonValue metadata)
    {
        if(segments.Any(segment=>segment.IndexOf('\0')>=0))throw new NotSupportedException("MongoDB metadata field names cannot contain NUL.");
        // Both dictionary representations are already part of this provider's read contract.
        BsonValue root=Choose(Op("$eq",Type(metadata),Literal("array")),new BsonDocument("$arrayToObject",metadata),metadata);
        BsonValue Walk(BsonValue input,int index)
        {
            if (index == segments.Count) return input;
            var name = prefix + index;
            BsonValue current = "$$" + name;
            var next = new BsonDocument("$getField", new BsonDocument
            {
                { "field", Literal(segments[index]) },
                { "input", Choose(Op("$eq", Type(current), Literal("object")), current, Literal(new BsonDocument())) }
            });
            return new BsonDocument("$let", new BsonDocument
                { { "vars", new BsonDocument(name, input) }, { "in", Walk(next, index + 1) } });
        }
        // Resolve the property in a variable so the predicate does not inherit the path's BSON depth.
        var pathVariable = prefix + "path";
        return new BsonDocument("$let", new BsonDocument
            { { "vars", new BsonDocument(pathVariable, Walk(root, 0)) }, { "in", predicate("$$" + pathVariable) } });
    }
    private static BsonValue MetadataDate(BsonValue value,CosmicQueryPath path)
    {
        var pointer="/"+string.Join("/",path.Segments.Select(segment=>segment.Replace("~","~0").Replace("/","~1")));
        var matches=new BsonDocument("$filter",new BsonDocument{
            {"input",Op("$ifNull",MetadataDocumentField(path,"MetaDataExactUtcTicks"),Literal(new BsonArray()))},
            {"as","cqldateentry"},{"cond",Op("$eq","$$cqldateentry.Path",Literal(pointer))}});
        // Legacy records have only their actual millisecond projection. New records
        // carry the exact ticks in the existing storage-owned precision companion.
        var projected=Op("$add",Op("$multiply",new BsonDocument("$toLong",value),Literal(TimeSpan.TicksPerMillisecond)),
            Literal(DateTime.UnixEpoch.Ticks));
        var exact=new BsonDocument("$let",new BsonDocument{
            {"vars",new BsonDocument("cqldateentries",matches)},
            {"in",Choose(Op("$eq",new BsonDocument("$size","$$cqldateentries"),Literal(0)),projected,
                new BsonDocument("$let",new BsonDocument{{"vars",new BsonDocument("cqldatefirst",Op("$arrayElemAt","$$cqldateentries",Literal(0)))},{"in","$$cqldatefirst.Ticks"}}))}});
        return Choose(Op("$eq",Type(value),Literal("date")),exact,
            Choose(Op("$eq",Type(value),Literal("null")),Literal(BsonNull.Value),Literal(new BsonDocument())));
    }
    private static BsonValue At(CosmicQueryPath path,Func<BsonValue,BsonValue> predicate,string prefix="cqlm")
        =>path.IsMetadata?Metadata(path,value=>WithMetadataOperand(value,path,predicate,prefix),prefix):predicate(Canonical(path));
    internal static BsonValue ComparableGuid(BsonValue value)
    {
        var text = new BsonDocument("$replaceAll", new BsonDocument {
            {"input", new BsonDocument("$toLower", value)}, {"find", Literal("-")}, {"replacement", Literal("")} });
        // MongoDB emits uppercase hex; string UUIDs normalize to lowercase.
        var hex = new BsonDocument("$toLower", new BsonDocument("$convert", new BsonDocument {
            {"input", value}, {"to", "string"}, {"format", "hex"} }));
        var legacy = Op("$and",
            Op("$gte", value, Literal(new BsonBinaryData(new byte[16], BsonBinarySubType.UuidLegacy))),
            Op("$lte", value, Literal(new BsonBinaryData(Enumerable.Repeat((byte)255,16).ToArray(), BsonBinarySubType.UuidLegacy))));
        var reversed = Op("$concat", new[] {6,4,2,0,10,8,14,12}
            .Select(offset => (BsonValue)Op("$substrBytes", "$$cqlguidhex", Literal(offset), Literal(2)))
            .Concat(new[] {(BsonValue)Op("$substrBytes", "$$cqlguidhex", Literal(16), Literal(16))}).ToArray());
        var binary = new BsonDocument("$let", new BsonDocument {
            {"vars", new BsonDocument("cqlguidhex", hex)}, {"in", Choose(legacy, reversed, "$$cqlguidhex")} });
        return Choose(Op("$eq",Type(value),Literal("null")), Literal(BsonNull.Value),
            Choose(Op("$eq",Type(value),Literal("string")), text, binary));
    }
    private static BsonValue FieldDomain(BsonValue value,CosmicQueryPath path)
    {
        var valid = Domain(value,path.ValueType,path.IsMetadata);
        return path.ValueType==typeof(string) || Nullable.GetUnderlyingType(path.ValueType)!=null
            ? Op("$or",valid,Op("$eq",Type(value),Literal("null"))) : valid;
    }
    private static BsonValue FieldComparison(CosmicQueryFieldComparison fields)
        => At(fields.Left,left=>At(fields.Right,right=> {
            var operation=fields.Operator switch {
                CosmicQueryComparisonOperator.Equal=>"$eq", CosmicQueryComparisonOperator.NotEqual=>"$ne",
                CosmicQueryComparisonOperator.GreaterThan=>"$gt", CosmicQueryComparisonOperator.GreaterThanOrEqual=>"$gte",
                CosmicQueryComparisonOperator.LessThan=>"$lt", CosmicQueryComparisonOperator.LessThanOrEqual=>"$lte",
                _=>throw new NotSupportedException("MongoDB CQL field operator is unsupported.") };
            var valid=Op("$and",FieldDomain(left,fields.Left),FieldDomain(right,fields.Right));
            var guid=(Nullable.GetUnderlyingType(fields.Left.ValueType)??fields.Left.ValueType)==typeof(Guid);
            var comparison=Op(operation,guid?ComparableGuid(left):left,guid?ComparableGuid(right):right);
            if(fields.Operator!=CosmicQueryComparisonOperator.Equal && fields.Operator!=CosmicQueryComparisonOperator.NotEqual)
                comparison=Op("$and",Op("$ne",Type(left),Literal("null")),Op("$ne",Type(right),Literal("null")),comparison);
            return Choose(valid,comparison,Literal(false));
        },"cqlright"),"cqlleft");
    // An "any ancestor satisfies" test cannot be one expression: it walks up the parent chain with a lookup per level.
    // Translate() refers to a field that AddAncestorStages() computes before the match; a query shape that does not add those
    // stages sees a missing field, which is false, so the rule fails closed (it never admits more).
    private readonly Dictionary<CosmicQueryAnyAncestor,string> ancestorFields=new();

    private string AncestorField(CosmicQueryAnyAncestor node)
    {
        if(!ancestorFields.TryGetValue(node,out var name)){name="_anc"+ancestorFields.Count;ancestorFields[node]=name;}
        return name;
    }

    /// <summary>
    /// Adds, per ancestor condition, stages that walk up ParentHolonId one bounded level at a time and leave a boolean in the
    /// condition's field. The matched ancestor need not be readable by the caller: the right comes from its flag.
    /// </summary>
    private bool AddAncestorStages(List<BsonDocument> pipeline)
    {
        if(ancestorFields.Count==0)return false;
        long stageCount=pipeline.Count+2L;
        foreach(var pair in ancestorFields)
        {
            stageCount+=1L+2L*pair.Key.Traversal.MaximumDepth;
            if(stageCount>1000)throw new MongoCqlLimitException();
        }
        var empty=Guid.Empty.ToString("D");
        BsonValue Id(string field)=>new BsonDocument("$toLower",new BsonDocument("$ifNull",new BsonArray {"$"+field,empty}));
        foreach(var pair in ancestorFields.ToArray())
        {
            var field=pair.Value;var next=field+"Next";var up=field+"Up";
            var predicate=Translate(pair.Key.Predicate,0);
            pipeline.Add(new("$set",new BsonDocument {{field,Literal(false)},{next,Id("ParentHolonId")}}));
            for(var level=0;level<pair.Key.Traversal.MaximumDepth;level++)
            {
                // Once matched, stop looking: point at nothing.
                var pointer=Choose("$"+field,Literal(empty),"$"+next);
                pipeline.Add(new("$lookup",new BsonDocument {
                    {"from","Holon"},{"let",new BsonDocument("p",pointer)},
                    {"pipeline",new BsonArray {
                        new BsonDocument("$match",new BsonDocument("$expr",Op("$and",Op("$ne","$$p",Literal(empty)),Op("$eq",Id("HolonId"),"$$p")))),
                        new BsonDocument("$limit",1),
                        new BsonDocument("$project",new BsonDocument {{"_id",0},{"matched",predicate},{"parent",Id("ParentHolonId")}})}},
                    {"as",up}}));
                BsonValue Pluck(string name)=>new BsonDocument("$map",new BsonDocument {{"input","$"+up},{"as","a"},{"in","$$a."+name}});
                pipeline.Add(new("$set",new BsonDocument {
                    {field,Op("$or","$"+field,new BsonDocument("$anyElementTrue",new BsonArray {Pluck("matched")}))},
                    {next,Op("$ifNull",new BsonDocument("$arrayElemAt",new BsonArray {Pluck("parent"),0}),Literal(empty))},
                    // All expressions observe the input document. Remove the temporary lookup
                    // in this same stage, preserving the full walk within hosted stage limits.
                    {up,"$$REMOVE"}}));
            }
        }
        return true;
    }

    private BsonValue TranslateLogical(CosmicQueryLogical logical, int depth)
    {
        var operands = new BsonArray();
        void AddOperand(CosmicQueryPredicate predicate, int operandDepth)
        {
            if (predicate is CosmicQueryLogical nested && nested.IsAnd == logical.IsAnd)
            {
                // Charge every original node and level even when the native expression is flat.
                if (++nodes > 2048 || operandDepth > 64) throw new MongoCqlLimitException();
                AddOperand(nested.Left, operandDepth + 1);
                AddOperand(nested.Right, operandDepth + 1);
                return;
            }
            operands.Add(Translate(predicate, operandDepth));
        }
        AddOperand(logical.Left, depth + 1);
        AddOperand(logical.Right, depth + 1);
        return new BsonDocument(logical.IsAnd ? "$and" : "$or", operands);
    }

    private BsonValue Translate(CosmicQueryPredicate predicate,int depth)
    {
        if(++nodes>2048||depth>64)throw new MongoCqlLimitException();
        switch(predicate)
        {
            case CosmicQueryAnyAncestor ancestor:return "$"+AncestorField(ancestor);
            case CosmicQueryFieldComparison fields:return FieldComparison(fields);
            case CosmicQueryBoolean boolean:return Literal(boolean.Value);
            case CosmicQueryLogical logical:return TranslateLogical(logical, depth);
            case CosmicQueryNot not:return Op("$not",Translate(not.Operand,depth+1));
            // $cond guards $in, which errors on a non-array operand; a non-array value never matches.
            case CosmicQueryMetadataContains contains:return Metadata(contains.Segments,value=>
                Op("$cond",Op("$isArray",value),Op("$in",Literal(contains.Element),value),Literal(false)));
            case CosmicQueryMetadataTest test:return Metadata(test.Segments,value=>test.Kind==CosmicQueryMetadataTestKind.IsNull
                ?Op("$eq",Type(value),Literal("null")):Op("$ne",Type(value),Literal("missing")));
            case CosmicQueryComparison comparison:return At(comparison.Path,value=>{
                if(comparison.Literal.Kind==CosmicQueryScalarKind.Null)
                    return comparison.Operator==CosmicQueryComparisonOperator.Equal?Op("$eq",Type(value),Literal("null"))
                        :Domain(value,comparison.Path.ValueType,comparison.Path.IsMetadata);
                var symbol=comparison.Operator switch{
                    CosmicQueryComparisonOperator.Equal=>"$eq",CosmicQueryComparisonOperator.NotEqual=>"$ne",
                    CosmicQueryComparisonOperator.GreaterThan=>"$gt",CosmicQueryComparisonOperator.GreaterThanOrEqual=>"$gte",
                    CosmicQueryComparisonOperator.LessThan=>"$lt",CosmicQueryComparisonOperator.LessThanOrEqual=>"$lte",
                    _=>throw new NotSupportedException("Unknown CQL comparison.")};
                var domain=Domain(value,comparison.Path.ValueType,comparison.Path.IsMetadata);
                BsonValue comparisonTest;
                if(GuidMetadata(comparison.Path))
                {
                    comparisonTest=Op("$in",GuidOperand(value),Literal(new BsonArray(GuidLiterals((Guid)comparison.Literal.Value))));
                    if(comparison.Operator==CosmicQueryComparisonOperator.NotEqual)comparisonTest=Op("$not",comparisonTest);
                }
                else comparisonTest=Op(symbol,value,Constant(comparison.Literal));
                var test=Choose(domain,comparisonTest,Literal(false));
                if(comparison.Operator!=CosmicQueryComparisonOperator.NotEqual)return test;
                if(!comparison.Path.IsMetadata)
                    return Op("$not",Choose(domain,Op("$eq",value,Constant(comparison.Literal)),Literal(false)));
                // Sparse metadata keeps missing/wrong-type paths outside the atomic domain,
                // while an explicit nullable null differs from every non-null literal.
                return comparison.Path.ValueType==typeof(string)||Nullable.GetUnderlyingType(comparison.Path.ValueType)!=null
                    ?Op("$or",test,Op("$eq",Type(value),Literal("null"))):test;
            });
            case CosmicQueryMembership membership:return At(membership.Path,value=>{
                var guard=Domain(value,membership.Path.ValueType,membership.Path.IsMetadata);
                if(membership.Values.Any(item=>item.Kind==CosmicQueryScalarKind.Null))guard=Op("$or",guard,Op("$eq",Type(value),Literal("null")));
                var guid=GuidMetadata(membership.Path);
                var values=new BsonArray(membership.Values.SelectMany(item=>guid&&item.Kind==CosmicQueryScalarKind.Guid
                    ?GuidLiterals((Guid)item.Value):new[]{((BsonDocument)Constant(item))["$literal"]}));
                return Choose(guard,Op("$in",guid?GuidOperand(value):value,Literal(values)),Literal(false));
            });
            case CosmicQueryStringLength length: return At(length.Path, value =>
                Utf16LengthComparison(value, length.Operator, length.Value));
            case CosmicQueryGeoDistance geo: return At(geo.Latitude, latitude => At(geo.Longitude, longitude =>
            {
                // O16: haversine great-circle distance with MongoDB trigonometry operators.
                BsonValue Rad(BsonValue degrees) => new BsonDocument("$degreesToRadians", new BsonDocument("$toDouble", degrees));
                BsonValue Sin(BsonValue x) => new BsonDocument("$sin", x);
                BsonValue Cos(BsonValue x) => new BsonDocument("$cos", x);
                BsonValue Half(BsonValue a, BsonValue b) => Op("$divide", Op("$subtract", a, b), Literal(2.0));
                var lat = Rad(latitude); var lon = Rad(longitude);
                var cLat = Literal(geo.CentreLatitude * Math.PI / 180); var cLon = Literal(geo.CentreLongitude * Math.PI / 180);
                var hav = Op("$add", Op("$pow", Sin(Half(lat, cLat)), Literal(2)),
                    Op("$multiply", Cos(lat), Cos(cLat), Op("$pow", Sin(Half(lon, cLon)), Literal(2))));
                var distance = Op("$multiply", Literal(2 * CosmicQueryGeoDistance.EarthRadiusKilometres),
                    new BsonDocument("$asin", new BsonDocument("$sqrt", Op("$min", hav, Literal(1.0)))));
                return Op("$cond", Op("$and", Op("$isNumber", latitude), Op("$isNumber", longitude)),
                    Op("$lte", distance, Literal(geo.Kilometres)), Literal(false));
            }, "cqlgeolon"), "cqlgeolat");
            case CosmicQueryFunctionComparison userFunction: return At(userFunction.Path, value =>
            {
                // Q56: the registered aggregation template; {value} and literal placeholders are replaced
                // by expression nodes after parsing, so values are never spliced into JSON text.
                if (userFunction.Function.MongoTemplate == null)
                    throw new NotSupportedException("CQL_CAPABILITY_UNSUPPORTED: the user-defined function has no MongoDB translation.");
                BsonValue Bound(BsonValue node) => node switch
                {
                    BsonString text when text.Value == "{value}" => value,
                    BsonString text when text.Value.Length > 2 && text.Value[0] == '{' && text.Value[^1] == '}' && int.TryParse(text.Value.Substring(1, text.Value.Length - 2), out var index)
                        => Literal(BsonValue.Create(userFunction.Arguments[index])),
                    BsonDocument document => new BsonDocument(document.Elements.Select(element => new BsonElement(element.Name, Bound(element.Value)))),
                    BsonArray array => new BsonArray(array.Select(Bound)),
                    _ => node
                };
                BsonDocument parsed;
                try { parsed = BsonDocument.Parse("{\"f\":" + userFunction.Function.MongoTemplate + "}"); }
                catch (Exception cause) { throw new NotSupportedException("The MongoDB template is not an aggregation expression.", cause); }
                var applied = Bound(parsed["f"]);
                var symbol = userFunction.Operator switch
                {
                    CosmicQueryComparisonOperator.Equal => "$eq", CosmicQueryComparisonOperator.NotEqual => "$ne",
                    CosmicQueryComparisonOperator.GreaterThan => "$gt", CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
                    CosmicQueryComparisonOperator.LessThan => "$lt", _ => "$lte"
                };
                var expected = userFunction.Function.SourceType == typeof(string) ? "string" : userFunction.Function.SourceType == typeof(bool) ? "bool" : null;
                var compared = Op(symbol, applied, Literal(BsonValue.Create(userFunction.Value)));
                return expected == null ? Op("$cond", Op("$isNumber", value), compared, Literal(false))
                    : Op("$cond", Op("$eq", Type(value), Literal(expected)), compared, Literal(false));
            });
            case CosmicQueryFullText fullText: return At(fullText.Path, value =>
            {
                // O16: each term is a whole word (letters/digits runs), case-insensitive, matched natively.
                var words = new BsonArray(fullText.Terms.Select(term => (BsonValue)new BsonDocument("$regexMatch", new BsonDocument {
                    { "input", value }, { "regex", Literal("(?:^|[^\\p{L}\\p{Nd}])" + term + "(?:[^\\p{L}\\p{Nd}]|$)") }, { "options", Literal("i") } })));
                return Op("$cond", Op("$eq", Type(value), Literal("string")), new BsonDocument("$and", words), Literal(false));
            });
            case CosmicQueryStringTransform transform: return At(transform.Path, value =>
            {
                BsonValue changed = transform.Kind == CosmicQueryStringTransformKind.Replace
                    ? new BsonDocument("$replaceAll", new BsonDocument { { "input", value }, { "find", Literal(transform.First) }, { "replacement", Literal(transform.Second) } })
                    : new BsonDocument("$trim", new BsonDocument { { "input", value }, { "chars", Literal(transform.First) } });
                // $replaceAll/$trim reject non-strings, so only string values are transformed.
                return Op("$cond", Op("$eq", Type(value), Literal("string")),
                    Op(transform.Equal ? "$eq" : "$ne", changed, Literal(transform.Value)), Literal(false));
            });
            case CosmicQueryLike like: return At(like.Path, value =>
                Choose(Domain(value, typeof(string)),
                    new BsonDocument("$regexMatch", new BsonDocument
                    {
                        { "input", value },
                        { "regex", Literal(like.Parsed.ToAnchoredNativeRegex()) }
                    }), Literal(false)));
            case CosmicQueryStringMatch match: return At(match.Path, value =>
                OrdinalStringMatch(value, match.Operator, match.Value));
            default:throw new NotSupportedException("MongoDB CQL predicate is unsupported.");
        }
    }

    // Stored and mapped strings use one native ordinal match expression.
    internal static BsonValue OrdinalStringMatch(BsonValue value,
        CosmicQueryStringOperator operation, string text)
    {
        BsonValue content = Literal(text);
        BsonValue expression;
        if (operation == CosmicQueryStringOperator.EndsWith)
        {
            var offset = Op("$subtract", new BsonDocument("$strLenBytes", value),
                new BsonDocument("$strLenBytes", content));
            expression = Choose(Op("$gte", offset, Literal(0)),
                Op("$eq", Op("$indexOfBytes", value, content, offset), offset), Literal(false));
        }
        else
            expression = Op(operation == CosmicQueryStringOperator.Contains ? "$gte" : "$eq",
                Op("$indexOfBytes", value, content), Literal(0));
        return Choose(Domain(value, typeof(string)), expression, Literal(false));
    }

    // Stored filters, mapped native filters and projected cells share UTF-16 semantics.
    internal static BsonValue Utf16LengthUnits(BsonValue value)
    {
        var supplementary = new BsonDocument("$regexFindAll", new BsonDocument
        {
            { "input", value },
            { "regex", Literal(@"[\x{10000}-\x{10FFFF}]") }
        });
        return Op("$add", new BsonDocument("$strLenCP", value),
            new BsonDocument("$size", supplementary));
    }

    internal static BsonValue Utf16LengthComparison(BsonValue value,
        CosmicQueryComparisonOperator operation, long bound)
    {
        var symbol = operation switch
        {
            CosmicQueryComparisonOperator.Equal => "$eq",
            CosmicQueryComparisonOperator.NotEqual => "$ne",
            CosmicQueryComparisonOperator.GreaterThan => "$gt",
            CosmicQueryComparisonOperator.GreaterThanOrEqual => "$gte",
            CosmicQueryComparisonOperator.LessThan => "$lt",
            CosmicQueryComparisonOperator.LessThanOrEqual => "$lte",
            _ => throw new NotSupportedException("Unknown string length comparison.")
        };
        return Choose(Domain(value, typeof(string)),
            Op(symbol, Utf16LengthUnits(value), Literal(bound)), Literal(false));
    }
}
internal sealed class MongoCqlLimitException():Exception("MongoDB CQL exceeds its node, BSON-depth, one-MiB query, result-count or 64-MiB projected-payload budget.");
