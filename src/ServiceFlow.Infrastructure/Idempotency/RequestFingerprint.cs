using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ServiceFlow.Infrastructure.Idempotency;

public static class RequestFingerprint
{
    public const string NormalizedContentType = "application/json;charset=utf-8";

    public static byte[] Compute(
        string method,
        string routeTemplate,
        string endpoint,
        string? canonicalQuery,
        IReadOnlyList<KeyValuePair<string, string>> significantHeaders,
        ReadOnlySpan<byte> canonicalBody)
    {
        var methodBytes = Encoding.ASCII.GetBytes(method.ToUpperInvariant());

        if (methodBytes.Length > byte.MaxValue)
        {
            throw G5Exception.Validation("The HTTP method is too long for the fingerprint format.");
        }

        var routeBytes = Encoding.UTF8.GetBytes(routeTemplate);
        var endpointBytes = Encoding.UTF8.GetBytes(endpoint);
        var contentTypeBytes = Encoding.ASCII.GetBytes(NormalizedContentType);

        using var buffer = new MemoryStream();

        buffer.Write("fp-v1"u8);
        buffer.WriteByte((byte)methodBytes.Length);
        buffer.Write(methodBytes);
        WriteLengthPrefixed(buffer, routeBytes);
        WriteLengthPrefixed(buffer, endpointBytes);

        if (string.IsNullOrEmpty(canonicalQuery))
        {
            buffer.WriteByte(0x00);
        }
        else
        {
            buffer.WriteByte(0x01);
            WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(canonicalQuery));
        }

        WriteLengthPrefixed(buffer, contentTypeBytes);

        var normalizedHeaders = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var header in significantHeaders)
        {
            var name = header.Key.Trim().ToLowerInvariant();
            var value = header.Value.Trim(' ', '\t');

            if (name.Length is < 1 or > byte.MaxValue)
            {
                throw G5Exception.Validation("A significant header name is invalid for the fingerprint format.");
            }

            if (name.Any(character => character > 0x7F))
            {
                throw G5Exception.Validation("A significant header name must be ASCII.");
            }

            if (!normalizedHeaders.TryAdd(name, value))
            {
                throw G5Exception.Validation($"The significant header '{name}' is duplicated.");
            }
        }

        if (normalizedHeaders.Count > ushort.MaxValue)
        {
            throw G5Exception.Validation("Too many significant headers for the fingerprint format.");
        }

        Span<byte> headerCount = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(headerCount, (ushort)normalizedHeaders.Count);
        buffer.Write(headerCount);

        foreach (var header in normalizedHeaders.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var name = Encoding.ASCII.GetBytes(header.Key);
            buffer.WriteByte((byte)name.Length);
            buffer.Write(name);
            WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(header.Value));
        }
        if (canonicalBody.IsEmpty)
        {
            buffer.WriteByte(0x00);
        }
        else
        {
            buffer.WriteByte(0x01);
            WriteLengthPrefixed(buffer, canonicalBody);
        }

        return SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    private static void WriteLengthPrefixed(Stream stream, ReadOnlySpan<byte> value)
    {
        if (value.Length > int.MaxValue)
        {
            throw G5Exception.Validation("A fingerprint component is too large.");
        }

        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, value.Length);
        stream.Write(length);
        stream.Write(value);
    }
}
