using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Geralt;

// Independent reader for the small, trusted, synthetic fixture in Program.cs.
// Literal v1 parameters intentionally do not reference production constants.
internal static class VersionOneChecks
{
    internal static bool ReadFixture(ReadOnlySpan<byte> data, ReadOnlySpan<byte> password, string expected)
    {
        if (!data.StartsWith("TRAZOBK\x01"u8)) return false;
        byte[] header = data[..48].ToArray();
        Span<byte> key = stackalloc byte[32];
        Argon2id.DeriveKey(key, password, header.AsSpan(8, 16), 3, 67_108_864);
        using var stream = new IncrementalXChaCha20Poly1305(header.AsSpan(24), key, false);
        CryptographicOperations.ZeroMemory(key);
        data = data[48..];
        using var logical = new MemoryStream();
        for (int i = 0; i < 6; i++)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(data);
            int size = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
            if (length > 4096 || size is < 18 or > 8192) return false;
            byte[] aad = [.. header, .. data[..8]];
            byte[] compressed = new byte[size - 17];
            var flag = stream.DecryptChunk(compressed, data.Slice(8, size), aad);
            data = data[(8 + size)..];
            using var brotli = new BrotliStream(new MemoryStream(compressed), CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            brotli.CopyTo(decoded);
            if (decoded.Length != length) return false;
            if (i == 5)
                return flag == IncrementalXChaCha20Poly1305.ChunkFlag.Final && data.IsEmpty &&
                    Encoding.UTF8.GetString(decoded.ToArray()) == $"{{\"sha256\":\"{expected}\"}}" &&
                    Convert.ToHexStringLower(SHA256.HashData(logical.ToArray())) == expected;
            if (flag != IncrementalXChaCha20Poly1305.ChunkFlag.Message) return false;
            decoded.WriteTo(logical);
            logical.WriteByte(10);
        }
        return false;
    }
}
