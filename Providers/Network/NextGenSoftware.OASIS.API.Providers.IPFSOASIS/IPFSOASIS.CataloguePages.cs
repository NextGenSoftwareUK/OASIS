using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS;

/// <summary>
/// The catalogue as a tree of small encrypted blocks under one root. Each section (record index, receipts, replica heads,
/// deliveries) is a hash trie: a leaf holds entries and splits into sixteen branches when it outgrows a page. Only pages
/// whose content changed are written, and publishing the single root CID is still the one atomic step. A root written in
/// the earlier single-block form is read as it is and paged on its next publication. Everything above this file works on
/// the whole catalogue object, as before.
/// </summary>
public partial class IPFSOASIS
{
    private const string PagedCatalogueSchema = "oasis-ipfs-catalogue-v3";
    private const string CataloguePageContext = "oasis/ipfs/private-index-page/v1";
    private static readonly string[] CatalogueSections =
        { "records", "conditionalReceipts", "replicaReceipts", "replicaHeads", "outboundDeliveries" };

    /// <summary>Target plaintext size of one page. Tests lower it to page small catalogues.</summary>
    internal int CataloguePageCharacters { get; set; } = 256 * 1024;

    // Pages are immutable, so their text is kept by CID, and a page whose text already has a CID is not written again.
    // Both hold only the last catalogue read or written.
    private ConcurrentDictionary<string, string> _pageText = new(StringComparer.Ordinal);
    private ConcurrentDictionary<string, string> _pageCids = new(StringComparer.Ordinal);

    private static string HashText(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static JObject ParsePage(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        return JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
    }

    private static InvalidDataException InvalidPage() => new("An IPFS catalogue page is invalid.");

    private string ProtectPage(string text)
    {
        const string tooLarge = "An encrypted IPFS catalogue entry exceeds the native query and replica read limit; nothing was published.";
        if (Encoding.UTF8.GetByteCount(text) > CqlMaximumEnvelopeBytes) throw new InvalidDataException(tooLarge);
        using var codec = OpenPrivateCodec();
        var envelope = codec.Encrypt(CataloguePageContext, text);
        return envelope.Length > CqlMaximumEnvelopeBytes ? throw new InvalidDataException(tooLarge) : envelope;
    }

    private async Task<string> ReadPageAsync(string cid, CancellationToken cancellationToken)
    {
        var envelope = await ReadCqlEnvelopeAsync(cid, cancellationToken).ConfigureAwait(false);
        using var codec = OpenPrivateCodec();
        return DecryptStoredPayload(codec, CataloguePageContext, envelope, cancellationToken);
    }

    private sealed class PageSet
    {
        public readonly ConcurrentDictionary<string, string> Text = new(StringComparer.Ordinal);
        public readonly ConcurrentDictionary<string, string> Cids = new(StringComparer.Ordinal);
        public void Keep(string cid, string text) { Text[cid] = text; Cids[HashText(text)] = cid; }
    }

    private void Retain(PageSet pages)
    {
        _pageText = pages.Text;
        _pageCids = pages.Cids;
    }

    /// <summary>Returns the whole catalogue for a decoded root: the root itself for the single-block forms.</summary>
    private async Task<JObject> ExpandCatalogueAsync(JObject root, CancellationToken cancellationToken = default)
    {
        if (root["schema"]?.Type != JTokenType.String || (string)root["schema"] != PagedCatalogueSchema)
            return root;
        if (root["sections"] is not JObject sections) throw InvalidPage();

        var catalogue = new JObject { ["schema"] = "oasis-ipfs-catalogue-v2" };
        foreach (var property in root.Properties().Where(property => property.Name is not ("schema" or "sections")))
            catalogue[property.Name] = property.Value.DeepClone();

        var pages = new PageSet();
        foreach (var section in sections.Properties())
        {
            var entries = new JObject();
            var node = section.Value as JObject ?? throw InvalidPage();
            if (node["cid"] != null)
                node = await LoadNodeAsync(ReplicaText(node["cid"]), pages, cancellationToken).ConfigureAwait(false);
            await CollectAsync(node, entries, pages, 0, cancellationToken).ConfigureAwait(false);
            catalogue[section.Name] = entries;
        }
        Retain(pages);
        return catalogue;
    }

    private async Task<string> LoadPageTextAsync(string cid, PageSet pages, CancellationToken cancellationToken)
    {
        if (!_pageText.TryGetValue(cid, out var text))
            text = await ReadPageAsync(cid, cancellationToken).ConfigureAwait(false);
        pages.Keep(cid, text);
        return text;
    }

    private async Task<JObject> LoadNodeAsync(string cid, PageSet pages, CancellationToken cancellationToken)
        => ParsePage(await LoadPageTextAsync(cid, pages, cancellationToken).ConfigureAwait(false));

    private async Task CollectAsync(JObject node, JObject entries, PageSet pages, int depth, CancellationToken cancellationToken)
    {
        if (node["branch"] is JObject branch)
        {
            if (depth >= 64) throw InvalidPage();
            foreach (var child in branch.Properties().OrderBy(child => child.Name, StringComparer.Ordinal))
                await CollectAsync(await LoadNodeAsync(ReplicaText(child.Value), pages, cancellationToken).ConfigureAwait(false),
                    entries, pages, depth + 1, cancellationToken).ConfigureAwait(false);
            return;
        }
        if (node["leaf"] is not JObject leaf) throw InvalidPage();
        foreach (var entry in leaf.Properties())
            entries.Add(entry.Name, entry.Value.DeepClone());
        if (node["chunked"] is not JObject chunked) return;
        foreach (var entry in chunked.Properties())
        {
            var text = new StringBuilder();
            foreach (var part in entry.Value as JArray ?? throw InvalidPage())
                text.Append(await LoadPageTextAsync(ReplicaText(part), pages, cancellationToken).ConfigureAwait(false));
            entries.Add(entry.Name, ParsePage("{\"v\":" + text + "}")["v"]);
        }
    }

    private async Task<string> StorePageAsync(string text, PageSet pages, CancellationToken cancellationToken)
    {
        var hash = HashText(text);
        if (!_pageCids.TryGetValue(hash, out var cid) && !pages.Cids.TryGetValue(hash, out cid))
        {
            var added = await IPFSClient.FileSystem.AddTextAsync(ProtectPage(text), cancel: cancellationToken).ConfigureAwait(false);
            cid = added.Id.ToString();
        }
        pages.Keep(cid, text);
        return cid;
    }

    private sealed record PageEntry(string Key, string Hash, JToken Value, string Text);

    // Record index entries are never split, so a point lookup reads one path. Other values too large for a page are chunked.
    private async Task<JObject> BuildNodeAsync(List<PageEntry> entries, int depth, bool chunk, PageSet pages,
        CancellationToken cancellationToken)
    {
        var limit = CataloguePageCharacters;
        bool IsChunked(PageEntry entry) => chunk && entry.Text.Length > limit / 2;
        long size = entries.Sum(entry => (long)entry.Key.Length + (IsChunked(entry) ? 128 : entry.Text.Length));
        if (size > limit && entries.Count > 1 && depth < 64)
        {
            var branch = new JObject();
            foreach (var group in entries.GroupBy(entry => entry.Hash[depth]).OrderBy(group => group.Key))
            {
                var child = await BuildNodeAsync(group.ToList(), depth + 1, chunk, pages, cancellationToken).ConfigureAwait(false);
                branch[group.Key.ToString()] = await StorePageAsync(child.ToString(Formatting.None), pages, cancellationToken)
                    .ConfigureAwait(false);
            }
            return new JObject { ["branch"] = branch };
        }

        var leaf = new JObject();
        var chunked = new JObject();
        foreach (var entry in entries)
        {
            if (!IsChunked(entry)) { leaf.Add(entry.Key, entry.Value.DeepClone()); continue; }
            var parts = new JArray();
            var length = Math.Max(2, limit / 2);
            for (var start = 0; start < entry.Text.Length;)
            {
                var count = Math.Min(length, entry.Text.Length - start);
                if (char.IsHighSurrogate(entry.Text[start + count - 1])) count--;
                parts.Add(await StorePageAsync(entry.Text.Substring(start, count), pages, cancellationToken).ConfigureAwait(false));
                start += count;
            }
            chunked.Add(entry.Key, parts);
        }
        var node = new JObject { ["leaf"] = leaf };
        if (chunked.HasValues) node["chunked"] = chunked;
        return node;
    }

    /// <summary>Writes the changed pages of <paramref name="catalogue"/> and returns the text of its new root block.</summary>
    private async Task<(string Root, PageSet Pages)> WriteCataloguePagesAsync(JObject catalogue, CancellationToken cancellationToken)
    {
        var sectionEntries = new List<(string Name, List<PageEntry> Entries)>();
        foreach (var name in CatalogueSections)
        {
            if (catalogue[name] == null) continue;
            var entries = GetReplicaObject(catalogue, name).Properties().Select(property => new PageEntry(property.Name,
                HashText(property.Name), property.Value, property.Value.ToString(Formatting.None))).ToList();
            // Refuse an unreadable record entry before anything is written.
            if (name == "records")
                foreach (var entry in entries.Where(entry => entry.Text.Length > CataloguePageCharacters))
                    ProtectPage(entry.Text);
            sectionEntries.Add((name, entries));
        }

        var root = new JObject { ["schema"] = PagedCatalogueSchema };
        foreach (var property in catalogue.Properties().Where(property => property.Name != "schema"
                     && !CatalogueSections.Contains(property.Name)))
            root[property.Name] = property.Value.DeepClone();

        var pages = new PageSet();
        var sections = new JObject();
        foreach (var (name, entries) in sectionEntries)
        {
            var node = await BuildNodeAsync(entries, 0, name != "records", pages, cancellationToken).ConfigureAwait(false);
            var text = node.ToString(Formatting.None);
            // A small section stays inside the root, so a small store is still one block.
            sections[name] = text.Length <= CataloguePageCharacters / 8 ? node
                : new JObject { ["cid"] = await StorePageAsync(text, pages, cancellationToken).ConfigureAwait(false) };
        }
        root["sections"] = sections;
        return (root.ToString(Formatting.None), pages);
    }

    /// <summary>The index entries for the requested record CIDs, reading only the pages on their paths.</summary>
    private async Task<Dictionary<string, HolonResume>> ReadCqlIndexAsync(string rootCid, IEnumerable<string> keys,
        CancellationToken cancellationToken)
    {
        var root = ParseCatalogue(UnprotectIndex(await ReadCqlEnvelopeAsync(rootCid, cancellationToken), cancellationToken));
        if (root["schema"]?.Type != JTokenType.String || (string)root["schema"] != PagedCatalogueSchema)
            return DeserializeLookup(root, out _);
        var records = root["sections"]?["records"] as JObject ?? throw InvalidPage();

        var fetched = new Dictionary<string, JObject>(StringComparer.Ordinal);
        async Task<JObject> Node(string cid)
        {
            if (!fetched.TryGetValue(cid, out var page))
                fetched[cid] = page = ParsePage(await ReadPageAsync(cid, cancellationToken));
            return page;
        }

        var found = new JObject();
        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            var hash = HashText(key);
            var node = records["cid"] == null ? records : await Node(ReplicaText(records["cid"]));
            var depth = 0;
            while (node != null && node["branch"] is JObject branch)
            {
                if (depth >= 64) throw InvalidPage();
                var child = branch[hash[depth++].ToString()];
                node = child == null ? null : await Node(ReplicaText(child));
            }
            if (node == null) continue;
            var leaf = node["leaf"] as JObject ?? throw InvalidPage();
            if (leaf[key] is JToken entry) found[key] = entry.DeepClone();
        }
        return DeserializeLookup(found, out _);
    }
}
