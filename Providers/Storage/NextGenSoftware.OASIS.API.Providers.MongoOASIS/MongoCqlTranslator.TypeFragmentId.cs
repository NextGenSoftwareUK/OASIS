using System;
using System.Linq;
using MongoDB.Bson;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    // A frozen TPT-only key; existing named split-part identities are unchanged.
    private static BsonValue TypeFragmentId(BsonValue rootGuid,string typeKey)
    {
        const string digits="0123456789abcdef";
        if(typeKey==null||typeKey.Length!=32||typeKey[0]!='1'
            ||typeKey.Any(character=>digits.IndexOf(character)<0))
            throw new ArgumentException("A type-fragment identity requires its frozen32lowercasehex key beginning with1.",nameof(typeKey));
        BsonValue Digit(int index)
        {
            var rootNibble=Op("$substrCP","$$cqltypefragmentroot",Literal(index),Literal(1));
            var rootValue=Op("$indexOfBytes",Literal(digits),rootNibble);
            var shifted=Op("$mod",Op("$add",rootValue,Literal(digits.IndexOf(typeKey[index]))),Literal(16));
            return Op("$substrCP",Literal(digits),shifted,Literal(1));
        }
        BsonValue Slice(int start,int length)=>Op("$substrCP","$$cqltypefragmentnonzero",Literal(start),Literal(length));
        var formatted=Op("$concat",Slice(0,8),Literal("-"),Slice(8,4),Literal("-"),Slice(12,4),Literal("-"),Slice(16,4),Literal("-"),Slice(20,12));
        var translated=Op("$concat",Enumerable.Range(0,32).Select(Digit).ToArray());
        var identity=SingleLet("cqltypefragmenttranslated",translated,
            SingleLet("cqltypefragmentnonzero",Choose(
                Op("$eq","$$cqltypefragmenttranslated",Literal(new string('0',32))),Literal(typeKey),"$$cqltypefragmenttranslated"),formatted));
        var normalized=new BsonDocument("$toLower","$$cqltypefragmentinput");
        var shape=new BsonDocument("$regexMatch",new BsonDocument{
            {"input","$$cqltypefragmentinput"},
            {"regex",Literal(@"\A[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z")}});
        var root= new BsonDocument("$replaceAll",new BsonDocument{
            {"input",normalized},{"find",Literal("-")},{"replacement",Literal("")}});
        var validString=Choose(shape,SingleLet("cqltypefragmentroot",root,
            Choose(Op("$ne","$$cqltypefragmentroot",Literal(new string('0',32))),identity,Literal(BsonNull.Value))),Literal(BsonNull.Value));
        // The outer condition keeps regex and string operators away from non-string BSON.
        return SingleLet("cqltypefragmentinput",rootGuid,
            Choose(Op("$eq",Type("$$cqltypefragmentinput"),Literal("string")),validString,Literal(BsonNull.Value)));
    }
}
