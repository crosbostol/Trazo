using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Geralt;
using SecretStream = Geralt.IncrementalXChaCha20Poly1305;

namespace Trazo.Backup;

// One independent Brotli stream per authenticated message. Secretstream handles
// nonce management, message ordering and the authenticated end of the archive.
internal sealed class EncryptedFrames : IDisposable
{
    internal const int MaxRecordBytes = 16 * 1024 * 1024;
    internal const int MaxControlBytes = 4096;
    private const long MaxTotalBytes = 2L * 1024 * 1024 * 1024;
    private static ReadOnlySpan<byte> Magic => "TRAZOBK\x01"u8;
    private readonly Stream file;
    private readonly SecretStream cipher;
    private readonly byte[] header = new byte[8 + Argon2id.SaltSize + SecretStream.HeaderSize];
    private long total;

    internal EncryptedFrames(Stream file, ReadOnlySpan<byte> passphrase, bool writing)
    {
        if (passphrase.Length is < 16 or > 1024)
            throw new ArgumentException("Expected 16–1024 passphrase bytes.");
        this.file = file;
        var salt = header.AsSpan(Magic.Length, Argon2id.SaltSize);
        if (writing)
        {
            Magic.CopyTo(header);
            RandomNumberGenerator.Fill(salt);
        }
        else
        {
            file.ReadExactly(header);
            if (!header.AsSpan().StartsWith(Magic))
                throw new InvalidDataException("Unrecognized backup or unsupported version.");
        }

        Span<byte> key = stackalloc byte[SecretStream.KeySize];
        try
        {
            // Fixed v1 profile. An untrusted file cannot choose the KDF cost.
            Argon2id.DeriveKey(key, passphrase, salt, iterations: 3, memorySize: 64 * 1024 * 1024);
            cipher = new SecretStream(header.AsSpan(header.Length - SecretStream.HeaderSize), key, writing);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    internal void WriteHeader() => file.Write(header);

    internal void Write(ReadOnlySpan<byte> json, bool final = false)
    {
        Count(json.Length, MaxRecordBytes);
        var buffer = new byte[BrotliEncoder.GetMaxCompressedLength(json.Length)];
        try
        {
            if (!BrotliEncoder.TryCompress(json, buffer, out int compressed, quality: 4, window: 22))
                throw new InvalidDataException("Compression failed.");
            var encrypted = new byte[compressed + SecretStream.TagSize];
            var aad = new byte[header.Length + 8];
            header.CopyTo(aad, 0);
            BinaryPrimitives.WriteInt32LittleEndian(aad.AsSpan(header.Length), json.Length);
            BinaryPrimitives.WriteInt32LittleEndian(aad.AsSpan(header.Length + 4), encrypted.Length);
            cipher.EncryptChunk(encrypted, buffer.AsSpan(0, compressed), aad,
                final ? SecretStream.ChunkFlag.Final : SecretStream.ChunkFlag.Message);
            file.Write(aad.AsSpan(header.Length));
            file.Write(encrypted);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    internal byte[] Read(int limit, bool final = false)
    {
        var aad = new byte[header.Length + 8];
        header.CopyTo(aad, 0);
        file.ReadExactly(aad.AsSpan(header.Length));
        int length = BinaryPrimitives.ReadInt32LittleEndian(aad.AsSpan(header.Length));
        int size = BinaryPrimitives.ReadInt32LittleEndian(aad.AsSpan(header.Length + 4));
        Count(length, limit);
        if (size <= SecretStream.TagSize || size > BrotliEncoder.GetMaxCompressedLength(length) + SecretStream.TagSize)
            throw new InvalidDataException("Invalid frame size.");

        var encrypted = new byte[size];
        file.ReadExactly(encrypted);
        var compressed = new byte[size - SecretStream.TagSize];
        try
        {
            var flag = cipher.DecryptChunk(compressed, encrypted, aad);
            if (flag != (final ? SecretStream.ChunkFlag.Final : SecretStream.ChunkFlag.Message))
                throw new InvalidDataException("Unexpected frame type.");
            var json = new byte[length];
            using var decoder = new BrotliDecoder();
            if (decoder.Decompress(compressed, json, out int consumed, out int written) != OperationStatus.Done ||
                consumed != compressed.Length || written != length)
                throw new InvalidDataException("Invalid compressed record.");
            return json;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(compressed);
        }
    }

    private void Count(int length, int limit)
    {
        if (length <= 0 || length > limit || (total += length) > MaxTotalBytes)
            throw new InvalidDataException("Backup size outside v1 limits.");
    }

    public void Dispose() => cipher.Dispose();
}
