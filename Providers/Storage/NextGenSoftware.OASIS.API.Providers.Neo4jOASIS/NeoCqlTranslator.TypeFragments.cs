using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Queries;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
internal sealed partial class NeoCqlTranslator
{
    private string ProjectionFor(CosmicQueryPath path)
        => path.Fragment==null?_projection:_projection+".__cosmicTypeFragments["+Bind(path.Fragment.Part.Name)+"]";
    // Pure Cypher identity expression; source ownership must still prove access,
    // uniqueness, parent binding and projection integrity before enrollment.
    internal string TypeFragmentId(string root,string key)
    {
        const string hex="0123456789abcdef";
        if(key==null||key.Length!=32||key[0]!='1'||key.Any(value=>hex.IndexOf(value)<0))
            throw new ArgumentException("A type identity key is 32 lowercase hex digits beginning with 1.");
        var digits=Bind(hex);var shifts=Bind(key.Select(value=>hex.IndexOf(value)).ToArray());
        var rootDigits="replace(toLower("+root+"),'-','')";
        var translation="reduce(cqlPartText='',cqlPartIndex IN range(0,31)|cqlPartText+substring("+digits
            +",(head([cqlPartDigit IN range(0,15) WHERE substring("+digits+",cqlPartDigit,1)=substring("+rootDigits
            +",cqlPartIndex,1)|cqlPartDigit])+"+shifts+"[cqlPartIndex])%16,1))";
        var formatted="substring(cqlPartTranslated,0,8)+'-'+substring(cqlPartTranslated,8,4)+'-'"
            +"+substring(cqlPartTranslated,12,4)+'-'+substring(cqlPartTranslated,16,4)+'-'+substring(cqlPartTranslated,20,12)";
        var valid="toLower("+root+") =~ "+Bind(NeoCqlProjection.GuidTextPattern)+" AND toLower("+root+")<>"+Bind(Guid.Empty.ToString("D"));
        return "CASE WHEN "+valid+" THEN head([cqlPartTranslated IN ["+translation+"]|CASE WHEN cqlPartTranslated="
            +Bind(new string('0',32))+" THEN "+Bind(Guid.ParseExact(key,"N").ToString("D"))+" ELSE "+formatted+" END]) ELSE null END";
    }
}
