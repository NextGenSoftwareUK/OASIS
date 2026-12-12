using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>Validate a frozen SOURCE delivery against its actual committed
/// after-images. Does not return an apply plan or authorize target storage.</summary>
public static class CommittedHolonReplicaSourceValidation
{
    public static void Validate(CommittedHolonReplicaRequest request,IEnumerable<IHolon> actualAcknowledgements)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan=CommittedHolonReplicaPlan.CreateTransport(request);
        var rows=actualAcknowledgements?.Take(checked(plan.Nodes.Count+1)).ToArray()??throw new ArgumentNullException(nameof(actualAcknowledgements));
        if(rows.Length==0||rows.Length!=plan.Nodes.Count||rows.Any(row=>row==null||row.Id==Guid.Empty)
            ||rows.Select(row=>row.Id).Distinct().Count()!=rows.Length
            ||!rows.Select(row=>row.Id).ToHashSet().SetEquals(plan.Nodes.Select(node=>node.Snapshot.Id)))
            throw new InvalidDataException("The committed source payload differs from its complete actual acknowledged identity set.");
        foreach(var row in rows)plan.ValidateAcknowledgedRecord(row);
    }
}
