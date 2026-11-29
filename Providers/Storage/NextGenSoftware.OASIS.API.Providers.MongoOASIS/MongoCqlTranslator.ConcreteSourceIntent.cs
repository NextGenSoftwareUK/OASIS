using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal sealed partial class MongoCqlTranslator
{
    private readonly Dictionary<string,CosmicConcreteTypeManifest> concreteTypeSourceManifests=new(StringComparer.Ordinal);
    private void CaptureConcreteSourceIntent<T>(CosmicQuery<T> query) where T:IHolon
    {
        foreach(var manifest in query.ConcreteTypeManifests)
        {
            if(concreteTypeSourceManifests.TryGetValue(manifest.RootContractIdentity,out var prior)&&prior.Fingerprint!=manifest.Fingerprint)
                throw new ArgumentException("One native command cannot mix conflicting concrete hierarchy manifests.");
            concreteTypeSourceManifests[manifest.RootContractIdentity]=manifest;
        }
        if(concreteTypeSourceManifests.Count>CosmicConcreteTypeCatalog.MaximumManifests)throw new MongoCqlLimitException();
    }
    private IReadOnlyList<CosmicConcreteTypeManifest> CapturedConcreteSourceIntent()
        =>Array.AsReadOnly(concreteTypeSourceManifests.Values.OrderBy(item=>item.RootContractIdentity,StringComparer.Ordinal).ToArray());
}
