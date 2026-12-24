using Trazo.Backup.Recovery;

internal sealed class TestTarget : MemorySandbox
{
    internal string Identity = Target;
    internal bool Isolated = true;
    internal bool Readable = true;
    internal bool Creatable = true;
    internal int Existing;
    internal Func<string, byte[], byte[]> OnRead = (_, data) => data;
    internal override string Name => Identity;
    internal override bool IsIsolated => Isolated;
    internal override bool CanRead => Readable;
    internal override bool CanCreate => Creatable;
    internal override int Count => base.Count + Existing;
    internal override byte[] Read(string id) => OnRead(id, base.Read(id));
}

// Simulate replacement by a second valid archive when the reader rewinds.
internal sealed class SwitchedArchive(byte[] first, byte[] second) : MemoryStream
{
    private MemoryStream current = new(first);
    public override long Position
    {
        get => current.Position;
        set
        {
            if (value == 0 && current.Position != 0) current = new(second);
            current.Position = value;
        }
    }
    public override int Read(Span<byte> buffer) => current.Read(buffer);
    public override int Read(byte[] buffer, int offset, int count) => current.Read(buffer, offset, count);
    public override int ReadByte() => current.ReadByte();
}
