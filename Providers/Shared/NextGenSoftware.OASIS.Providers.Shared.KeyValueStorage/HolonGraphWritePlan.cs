using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

public sealed record PlannedHolonWrite(IHolon Source,Holon Snapshot)
{
    public bool SelectsChildren { get; init; }
    public string CapturedIntentJson { get; init; }
    public IReadOnlyList<Guid> SelectedChildIds { get; init; } = Array.Empty<Guid>();
    public HolonChildCollectionState CapturedChildSelection { get; init; }
    public HolonChildRoleManifest RelationshipManifest { get; init; }
}

/// <summary>Validates and snapshots selected nodes without publishing identities or performing I/O.</summary>
public static class HolonGraphWritePlan
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type,bool> CompatibleSubtypes=new();

    /// <summary>A derived snapshot is compatible when storage may name its type (the binder's OASIS-types-only rule)
    /// and it hides no Holon property with <c>new</c>, so every Holon member still reads the captured value.</summary>
    private static bool RetainsDerivedSnapshot(IHolon source)
        =>source is Holon&&CompatibleSubtypes.GetOrAdd(source.GetType(),type=>StoredRecordJson.IsStorableType(type)&&
            !type.GetProperties(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance).Any(property=>
                property.DeclaringType!=null&&property.DeclaringType!=typeof(Holon)&&typeof(Holon).IsAssignableFrom(property.DeclaringType)&&
                typeof(Holon).GetProperty(property.Name,System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance)!=null&&
                (property.GetMethod??property.SetMethod)!.GetBaseDefinition().DeclaringType==property.DeclaringType));

    public static (List<IHolon> Roots,List<PlannedHolonWrite> Nodes) Create(IEnumerable<IHolon> input,bool children,bool recursive,int depth,int initialDepth)
        =>Create(input,children,recursive,depth,initialDepth,null);
    public static (List<IHolon> Roots,List<PlannedHolonWrite> Nodes) Create(IEnumerable<IHolon> input,bool children,bool recursive,int depth,int initialDepth,Action<IHolon> validateSource)
        =>Capture(input,children,recursive,depth,initialDepth,validateSource,false);

    /// <summary>Caller mutation admission. Receipt/replica graph validation uses structural Create instead.</summary>
    public static (List<IHolon> Roots,List<PlannedHolonWrite> Nodes) CreateForSave(IEnumerable<IHolon> input,bool children,bool recursive,int depth,int initialDepth,Action<IHolon> validateSource=null)
        =>Capture(input,children,recursive,depth,initialDepth,validateSource,true);

    private static (List<IHolon> Roots,List<PlannedHolonWrite> Nodes) Capture(IEnumerable<IHolon> input,bool children,bool recursive,int depth,int initialDepth,Action<IHolon> validateSource,bool mutation)
    {
        ArgumentNullException.ThrowIfNull(input);
        if(depth<0 || initialDepth<0) throw new ArgumentOutOfRangeException(nameof(depth));
        var roots=input.ToList();
        if(roots.Count==0) throw new ArgumentException("A nonempty graph is required.");
        var references=new HashSet<IHolon>(ReferenceEqualityComparer.Instance);
        var identities=new HashSet<Guid>();var nodes=new List<PlannedHolonWrite>();
        var memberships=new Dictionary<Guid,HolonChildCollectionState>();
        var pending=new Stack<(IHolon Source,long Depth,Guid? Parent,List<Guid> Siblings)>();
        for(var index=roots.Count-1;index>=0;index--)pending.Push((roots[index],initialDepth,null,null));
        while(pending.Count>0)
        {
            var (source,current,parent,siblings)=pending.Pop();
            if(source==null || !references.Add(source)) throw new ArgumentException("Selected graph has null/repeated nodes or a cycle.");
            var id=source.Id==Guid.Empty ? Guid.NewGuid():source.Id;
            if(!identities.Add(id)) throw new ArgumentException("Selected graph has duplicate identities.");
            siblings?.Add(id);
            if(parent.HasValue && source.ParentHolonId!=Guid.Empty && source.ParentHolonId!=parent.Value)
                throw new ArgumentException("Selected child has a conflicting parent identity.");
            validateSource?.Invoke(source);
            var selectsChildren = children && (depth==0 || current<depth) && (recursive || current==initialDepth);
            if(mutation && selectsChildren)HolonChangeTracking.ValidateChildSelectionForSave(source);
            var document=StoredRecordJson.CaptureInputToken<IHolon>(source) as JObject
                ??throw new ArgumentException("Selected graph input must capture a record object.");
            var captured=document.ToString(Newtonsoft.Json.Formatting.None);
            // A compatible Holon subtype keeps its persistent fields in the snapshot. Interface-only models, non-OASIS
            // (consumer) subclasses the storage binder refuses, and subtypes hiding Holon members use the canonical projection.
            if(!RetainsDerivedSnapshot(source))document.Remove("$type");
            // This JSON was just captured from input, not read from storage.
            var snapshot=StoredRecordJson.Project<Holon>(document);
            snapshot.Id=id;snapshot.ParentHolonId=parent ?? source.ParentHolonId;
            var childIds=new List<Guid>();
            nodes.Add(new PlannedHolonWrite(source,snapshot) { SelectsChildren = selectsChildren, CapturedIntentJson = captured,
                SelectedChildIds = childIds.AsReadOnly() });
            if(selectsChildren)
            {
                var membership=HolonChildCollectionState.Capture(source);
                memberships.Add(id,membership);
                var selected=membership.Children;
                for(var index=selected.Count-1;index>=0;index--)pending.Push((selected[index],current+1,id,childIds));
            }
        }
        var plannedIds=new Dictionary<IHolon,Guid>(ReferenceEqualityComparer.Instance);
        foreach(var node in nodes)plannedIds.Add(node.Source,node.Snapshot.Id);
        for(var index=0;index<nodes.Count;index++)
        {
            var node=nodes[index];
            if(memberships.TryGetValue(node.Snapshot.Id,out var membership))
            {
                var manifest=mutation && HolonChangeTracking.TryGetPreparedChildSelection(node.Source,out var prepared)
                    ? prepared:membership.CreateManifest(node.Snapshot.Id,child=>plannedIds[child]);
                if(manifest.ParentId!=node.Snapshot.Id || !new HashSet<Guid>(manifest.Roles.SelectMany(role=>role.ChildIds))
                    .SetEquals(node.SelectedChildIds))
                    throw new ArgumentException("Captured logical roles differ from the selected native graph.");
                nodes[index]=node with { RelationshipManifest=manifest, CapturedChildSelection=membership };
            }
            StoredRecordJson.EnsureSerializable(node.Snapshot);
        }
        return (roots,nodes);
    }
}
