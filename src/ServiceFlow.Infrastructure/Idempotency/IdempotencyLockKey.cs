using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ServiceFlow.Infrastructure.Idempotency;

public static class IdempotencyLockKey
{
    public static long Compute(
        G5Scope scope,
        Guid userId,
        Guid? branchId,
        string method,
        string endpoint,
        ReadOnlySpan<byte> keyHash)
    {
        var methodBytes = Encoding.ASCII.GetBytes(method.ToUpperInvariant());
        var endpointBytes = Encoding.UTF8.GetBytes(endpoint);

        using var buffer = new MemoryStream();

        buffer.Write("g5-v1"u8);
        buffer.WriteByte(scope == G5Scope.Branch ? (byte)0x01 : (byte)0x02);
        WriteGuid(buffer, userId);

        if (branchId is { } branch)
        {
            buffer.WriteByte(0x01);
            WriteGuid(buffer, branch);
        }
        else
        {
            buffer.WriteByte(0x00);
        }

        buffer.WriteByte((byte)methodBytes.Length);
        buffer.Write(methodBytes);

        Span<byte> endpointLength = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(endpointLength, endpointBytes.Length);
        buffer.Write(endpointLength);
        buffer.Write(endpointBytes);
        buffer.Write(keyHash);

        var digest = SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        return BinaryPrimitives.ReadInt64BigEndian(digest);
    }

    private static void WriteGuid(Stream stream, Guid value)
    {
        Span<byte> bytes = stackalloc byte[16];

        if (!value.TryWriteBytes(bytes, bigEndian: true, out _))
        {
            throw new InvalidOperationException("Unable to encode a UUID for the idempotency lock key.");
        }

        stream.Write(bytes);
    }
}
