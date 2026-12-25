using System;
using System.IO;
using System.Text;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS;

/// <summary>A host that does not own this IPFS store tried to write to it. Nothing was changed.</summary>
public sealed class IPFSCatalogueWriterRefusedException(string owner, string writer) : InvalidOperationException(
    $"This IPFS store is owned by writer '{owner}', and this host is writer '{writer}', so the write was refused. " +
    "Send writes through the owning host. To move ownership, stop that host, give this one its latest catalogue root and " +
    $"set CatalogueWriterTakeoverFrom to '{owner}'.")
{
    public string Owner { get; } = owner;
    public string Writer { get; } = writer;
}

/// <summary>
/// One writer per IPFS store. The owner is recorded in the catalogue root, so it travels with the data. IPFS has no lock or
/// compare-and-swap (https://docs.ipfs.tech/reference/kubo/rpc/), so this cannot stop two hosts that each continue from
/// their own copy of an older root unless the root they continue from already names another writer.
/// </summary>
public partial class IPFSOASIS
{
    private string _catalogueOwner;

    private string ResolveCatalogueWriterId(IPFSOASISSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CatalogueWriterId)) return settings.CatalogueWriterId.Trim();

        // Kept beside the durable root pointer where there is one, so it survives a regenerated DNA file.
        var path = string.IsNullOrWhiteSpace(settings.CatalogueRootPointerPath)
            ? OASISDNAManager.ResolveEffectiveOASISDNAPath(_OASISDNAPath) + ".ipfs.writer"
            : settings.CatalogueRootPointerPath + ".writer";
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temporary = path + ".next";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.ASCII.GetBytes(Guid.NewGuid().ToString("D")));
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: false);
        }
        var id = File.ReadAllText(path, Encoding.ASCII).Trim();
        return id.Length > 0 ? id : throw new InvalidDataException("The IPFS writer identity file is empty.");
    }

    // The caller holds both catalogue locks.
    private string EnsureCatalogueWriter(string owner, IPFSOASISSettings settings)
    {
        var writer = ResolveCatalogueWriterId(settings);
        if (!string.IsNullOrEmpty(owner) && owner != writer && owner != settings.CatalogueWriterTakeoverFrom?.Trim())
            throw new IPFSCatalogueWriterRefusedException(owner, writer);
        return writer;
    }
}
