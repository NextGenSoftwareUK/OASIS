using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    private sealed partial class CqlSqlTranslator
    {
        private readonly Dictionary<string,string> fragmentDocuments = new(StringComparer.Ordinal);

        // Renderer only. The native source owner MUST prove every required
        // fragment's exact cardinality, parent, access and work/payload budget
        // in the same snapshot before any user predicate/window is evaluated.
        private string MetadataDocument(CosmicQueryPath path)
        {
            if(path.Fragment == null) return CanonicalColumn("MetaDataJson");
            var field=path.Fragment;
            if(!path.IsMetadata || path.ValueType!=field.ValueType || path.Segments.Count!=1
                || !string.Equals(path.Segments[0],field.MetadataKey,StringComparison.Ordinal)
                || string.IsNullOrEmpty(field.Part.TypeIdentityKey))
                throw new NotSupportedException("SQLite fragment scalar must retain its captured field and type identity.");
            if(fragmentDocuments.TryGetValue(field.Part.TypeIdentityKey,out var document))return document;
            var identity=SqliteCqlTypeFragmentId.Expression(CanonicalColumn("Id"),field.Part.TypeIdentityKey,Bind);
            document="(SELECT \"__cosmic_tpt_fragment\".\"MetaDataJson\" FROM Holon AS \"__cosmic_tpt_fragment\" WHERE lower(\"__cosmic_tpt_fragment\".\"Id\")=("+identity+"))";
            fragmentDocuments.Add(field.Part.TypeIdentityKey,document);
            return document;
        }

        private string MetadataPredicate(CosmicQueryPath path,Func<string,string> condition,string prefix="m")
            => "EXISTS ("+MetadataSubquery(path,_=>"1",condition,prefix)+")";

        private string MetadataSubquery(CosmicQueryPath path,Func<string,string> projection,
            Func<string,string> condition,string prefix)
            => MetadataSubquery(path.Segments,projection,condition,prefix,MetadataDocument(path));
    }
}