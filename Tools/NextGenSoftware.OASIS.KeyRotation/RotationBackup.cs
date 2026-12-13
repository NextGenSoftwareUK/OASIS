using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>The first line of a backup file: what was rotated, and where.</summary>
internal sealed record BackupHeader(
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("keySet")] KeySet KeySet,
    [property: JsonPropertyName("store")] string Store,
    [property: JsonPropertyName("target")] string Target,
    [property: JsonPropertyName("createdUtc")] DateTimeOffset CreatedUtc)
{
    internal const string FormatName = "oasis-key-rotation-backup";
    internal const int CurrentVersion = 1;
}

internal sealed record BackupChange(
    [property: JsonPropertyName("kind")] FieldKind Kind,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("archiveIndex")] int? ArchiveIndex,
    [property: JsonPropertyName("old")] string Old,
    [property: JsonPropertyName("new")] string New);

internal sealed record BackupChecksum(
    [property: JsonPropertyName("archiveIndex")] int ArchiveIndex,
    [property: JsonPropertyName("old")] string Old,
    [property: JsonPropertyName("new")] string New);

internal sealed record BackupEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("changes")] IReadOnlyList<BackupChange> Changes,
    [property: JsonPropertyName("checksums")] IReadOnlyList<BackupChecksum> Checksums)
{
    internal static BackupEntry From(StoreWrite write) => new(write.RecordId,
        write.Changes.Select(change => new BackupChange(change.Location.Kind, change.Location.Path, change.Location.ArchiveIndex, change.Expected, change.Replacement)).ToList(),
        write.Checksums.Select(checksum => new BackupChecksum(checksum.ArchiveIndex, checksum.Expected, checksum.Replacement)).ToList());

    /// <summary>The planned write as it was backed up: old values expected, new values written.</summary>
    internal StoreWrite ToWrite() => new(Id,
        Changes.Select(change => new FieldChange(new FieldLocation(change.Kind, change.Path, change.ArchiveIndex), change.Old, change.New)).ToList(),
        Checksums.Select(checksum => new ChecksumChange(checksum.ArchiveIndex, checksum.Old, checksum.New)).ToList());
}

/// <summary>
/// Appends the stored ciphertext of every record to a new local file before that record is written, one JSON line
/// per record, flushed to disk before the write. It holds ciphertext only (old and new), never plaintext; but the
/// old ciphertext decrypts with the old key, so the file is as sensitive as the old key and must be kept offline.
/// </summary>
internal sealed class BackupWriter : IDisposable
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false
    };

    private readonly FileStream _stream;

    private BackupWriter(FileStream stream) => _stream = stream;

    public int Entries { get; private set; }

    /// <summary>Creates the file; refuses to overwrite one that exists.</summary>
    internal static BackupWriter Create(string path, BackupHeader header)
    {
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            var writer = new BackupWriter(stream);
            writer.WriteLine(JsonSerializer.Serialize(header, Json));
            return writer;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Writes the entry and flushes it to disk; the store write may only follow a successful return.</summary>
    internal void Append(StoreWrite write)
    {
        WriteLine(JsonSerializer.Serialize(BackupEntry.From(write), Json));
        Entries++;
    }

    private void WriteLine(string line)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
        _stream.Write(bytes, 0, bytes.Length);
        _stream.Flush(flushToDisk: true);
    }

    public void Dispose() => _stream.Dispose();
}

internal static class BackupReader
{
    internal static (BackupHeader Header, IReadOnlyList<BackupEntry> Entries) Read(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8);
        string? first = reader.ReadLine();

        BackupHeader header = (first == null ? null : JsonSerializer.Deserialize<BackupHeader>(first, BackupWriter.Json))
            ?? throw new InvalidDataException("The backup file has no header.");

        if (header.Format != BackupHeader.FormatName || header.Version != BackupHeader.CurrentVersion)
            throw new InvalidDataException("The file is not a key rotation backup this tool can read.");

        var entries = new List<BackupEntry>();
        string? line;

        while ((line = reader.ReadLine()) != null)
        {
            if (line.Length == 0)
                continue;

            BackupEntry entry = JsonSerializer.Deserialize<BackupEntry>(line, BackupWriter.Json)
                ?? throw new InvalidDataException("A backup entry is empty.");

            if (string.IsNullOrEmpty(entry.Id) || entry.Changes == null || entry.Checksums == null)
                throw new InvalidDataException("A backup entry is incomplete.");

            entries.Add(entry);
        }

        return (header, entries);
    }
}
