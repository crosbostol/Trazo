namespace Trazo.Backup.Recovery;

// This double has no remote adapter, connection string, upsert or delete API.
// Keep every physical ID, but retain document bytes only for the current record.
internal class MemorySandbox
{
    internal const string Target = "empty-memory";
    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> batch = new(StringComparer.Ordinal);

    internal virtual string Name => Target;
    internal virtual bool IsIsolated => true;
    internal virtual bool CanRead => true;
    internal virtual bool CanCreate => true;
    internal virtual int Count => ids.Count;

    internal void RequireState(int expected)
    {
        if (Name != Target || !IsIsolated || !CanRead || !CanCreate || Count != expected)
            throw new InvalidOperationException("Invalid sandbox state or access.");
    }

    internal void BeginRecord(int expected)
    {
        RequireState(expected);
        ReleaseBuffers();
    }

    internal void ReleaseBuffers()
    {
        foreach (var content in batch.Values)
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(content);
        batch.Clear();
    }

    internal void Create(string id, byte[] bytes)
    {
        if (!ids.Add(id)) throw new InvalidDataException("Duplicate physical ID.");
        batch.Add(id, bytes);
    }

    internal virtual byte[] Read(string id) => batch.TryGetValue(id, out var value)
        ? value : throw new InvalidDataException("Missing document.");
}
