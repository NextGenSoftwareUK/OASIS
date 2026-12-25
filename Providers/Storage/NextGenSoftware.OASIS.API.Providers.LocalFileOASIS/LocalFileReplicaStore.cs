using System.Collections.Concurrent;
using System.Text;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;

/// <summary>
/// The LocalFile side of <see cref="HolonStateReplica"/>: records stay one "id.json" file each, replica state is one file,
/// and one exclusive lock file admits one writer. A change to several files is first written whole to a journal (flushed,
/// then renamed into place), which is the commit; the files are then replaced and the journal removed. A journal left by
/// a stopped process is applied before anything else is read or written.
/// </summary>
internal sealed class LocalFileReplicaStore : IHolonReplicaStateStore
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string _root;
    private readonly string _records;
    private readonly string _state;
    private readonly string _journal;
    private readonly string _lock;

    public LocalFileReplicaStore(string basePath, string recordDirectory)
    {
        Endpoint = Path.TrimEndingDirectorySeparator(Path.GetFullPath(basePath));
        _root = Path.Combine(Endpoint, "HolonReplica");
        _records = recordDirectory;
        _state = Path.Combine(_root, "state.json");
        _journal = Path.Combine(_root, "journal.json");
        _lock = Path.Combine(_root, "writer.lock");
    }

    public string Endpoint { get; }

    public async Task<T> ExecuteAsync<T>(Func<IHolonReplicaStateSession, T> work, CancellationToken cancellationToken = default)
    {
        // Calls in this process take turns; another process holding the file lock is refused.
        var gate = Gates.GetOrAdd(Endpoint, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_root);
            Directory.CreateDirectory(_records);
            FileStream held;
            try { held = new FileStream(_lock, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException cause)
            {
                throw new HolonReplicaStoreBusyException(
                    $"Another writer holds the LocalFile store '{Endpoint}'. Only one process may write to it at a time.", cause);
            }
            using (held)
            {
                Recover();
                return work(new Session(this));
            }
        }
        finally { gate.Release(); }
    }

    private string RecordPath(Guid id) => Path.Combine(_records, id.ToString("D") + ".json");
    /// <summary>Reads a record while still letting a writer rename its replacement over it.</summary>
    internal static async Task<string> ReadSharedAsync(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 8192,
            FileOptions.Asynchronous);
        using var reader = new StreamReader(file, Encoding.UTF8);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static string ReadShared(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(file, Utf8);
        return reader.ReadToEnd();
    }


    private void Recover()
    {
        if (!File.Exists(_journal)) return;
        var journal = JObject.Parse(File.ReadAllText(_journal, Utf8));
        var records = ((JObject)journal["records"]!).Properties()
            .ToDictionary(entry => Guid.ParseExact(entry.Name, "D"), entry => (string?)entry.Value);
        Apply((string?)journal["state"], records!);
        File.Delete(_journal);
    }

    private void Apply(string? state, IReadOnlyDictionary<Guid, string> records)
    {
        foreach (var record in records)
        {
            if (record.Value == null) File.Delete(RecordPath(record.Key));
            else Replace(RecordPath(record.Key), record.Value);
        }
        if (state != null) Replace(_state, state);
    }

    private static void Replace(string path, string content)
    {
        var temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = Utf8.GetBytes(content);
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private sealed class Session(LocalFileReplicaStore store) : IHolonReplicaStateSession
    {
        public string ReadState() => File.Exists(store._state) ? ReadShared(store._state) : null!;

        public string ReadRecord(Guid id)
            => File.Exists(store.RecordPath(id)) ? ReadShared(store.RecordPath(id)) : null!;

        public IEnumerable<Guid> ReadRecordIds()
        {
            foreach (var file in Directory.EnumerateFiles(store._records, "*.json"))
                yield return Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var id) ? id
                    : throw new InvalidDataException("A file in the record directory is not named by a record id: " + file);
        }

        public void Commit(string state, IReadOnlyDictionary<Guid, string> records)
        {
            // One file is replaced atomically by its own rename, so it needs no journal.
            if (records.Count + (state == null ? 0 : 1) > 1)
            {
                var changes = new JObject();
                foreach (var record in records) changes[record.Key.ToString("D")] = record.Value;
                Replace(store._journal, new JObject { ["state"] = state, ["records"] = changes }
                    .ToString(Newtonsoft.Json.Formatting.None));
                store.Apply(state, records);
                File.Delete(store._journal);
            }
            else store.Apply(state, records);
        }
    }
}
