using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ServiceFlow.Infrastructure.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5FingerprintTests
{
    private const string SyntheticEndpoint = "/api/v1/example/query-create";

    [Fact]
    public void Query_route_endpoint_header_and_body_changes_alter_the_fingerprint()
    {
        var baseline = Compute();

        Assert.NotEqual(baseline, Compute(query: "a=1"));
        Assert.NotEqual(Compute(query: "a=1"), Compute(query: "a=2"));
        Assert.NotEqual(Compute(query: "a=1"), Compute(query: "a=10"));

        Assert.NotEqual(baseline, Compute(route: "/api/v1/example/query-create-v2"));
        Assert.NotEqual(baseline, Compute(endpoint: "/api/v1/example/query-create/extra"));

        var withHeader = Compute(headers: new[] { new KeyValuePair<string, string>("if-match", "\"v1\"") });
        Assert.NotEqual(baseline, withHeader);
        Assert.NotEqual(
            withHeader,
            Compute(headers: new[] { new KeyValuePair<string, string>("if-match", "\"v2\"") }));

        Assert.NotEqual(baseline, Compute(body: "{\"name\":\"Other\"}"));
        Assert.Equal(
            Compute(body: "{\"name\":\"Test\",\"count\":1}"),
            Compute(body: "{ \"count\" : 1, \"name\" : \"Test\" }"));

        Assert.Equal("application/json;charset=utf-8", RequestFingerprint.NormalizedContentType);
    }

    [Fact]
    public void Significant_headers_are_normalized_and_sorted_before_hashing()
    {
        var baseline = Compute(headers: new[] { new KeyValuePair<string, string>("if-match", "\"v1\"") });
        var reordered = Compute(headers: new[]
        {
            new KeyValuePair<string, string>("etag", "\"e1\""),
            new KeyValuePair<string, string>("If-Match", "  \"v1\" ")
        });
        var sorted = Compute(headers: new[]
        {
            new KeyValuePair<string, string>("If-Match", "\"v1\""),
            new KeyValuePair<string, string>("etag", "\"e1\"")
        });

        Assert.NotEqual(baseline, reordered);
        Assert.Equal(reordered, sorted);
    }

    [PostgresFact]
    public async Task Non_significant_headers_do_not_change_the_fingerprint_and_production_query_is_rejected()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = G5HttpRequestValidationTests.CustomerBody(G5HttpRequestValidationTests.NewTag());
        const string key = "g5-fingerprint-headers-1";

        using (var first = await harness.Admin.SendAsync(G5HttpSession.CreatePost("/api/v1/customers", body, key)))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        }

        var replayRequest = G5HttpSession.CreatePost("/api/v1/customers", body, key, accept: "Application/JSON");
        replayRequest.Headers.TryAddWithoutValidation("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01");
        replayRequest.Headers.TryAddWithoutValidation("Request-Id", "|g5-test.1.");

        using (var replay = await harness.Admin.SendAsync(replayRequest))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        using (var query = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers?x=1", body, "g5-fingerprint-query-001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, query.StatusCode);
            Assert.Equal("validation_error", await G5HttpRequestValidationTests.ReadErrorCodeAsync(query));
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    [Fact]
    public void Fingerprint_bytes_bind_the_content_type_component()
    {
        var canonical = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes("{\"name\":\"Test\"}"));
        var fingerprint = RequestFingerprint.Compute(
            "POST",
            SyntheticEndpoint,
            SyntheticEndpoint,
            null,
            Array.Empty<KeyValuePair<string, string>>(),
            canonical);

        var productionBytes = SerializeFingerprint(
            "POST",
            SyntheticEndpoint,
            SyntheticEndpoint,
            null,
            Array.Empty<KeyValuePair<string, string>>(),
            RequestFingerprint.NormalizedContentType,
            canonical);

        Assert.Equal(fingerprint, SHA256.HashData(productionBytes));

        var otherContentTypeBytes = SerializeFingerprint(
            "POST",
            SyntheticEndpoint,
            SyntheticEndpoint,
            null,
            Array.Empty<KeyValuePair<string, string>>(),
            "application/json;charset=utf-16",
            canonical);

        Assert.NotEqual(fingerprint, SHA256.HashData(otherContentTypeBytes));
    }

    private static byte[] SerializeFingerprint(
        string method,
        string routeTemplate,
        string endpoint,
        string? canonicalQuery,
        IReadOnlyList<KeyValuePair<string, string>> significantHeaders,
        string contentType,
        byte[] canonicalBody)
    {
        using var buffer = new MemoryStream();
        var methodBytes = Encoding.ASCII.GetBytes(method.ToUpperInvariant());

        buffer.Write("fp-v1"u8);
        buffer.WriteByte((byte)methodBytes.Length);
        buffer.Write(methodBytes);
        WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(routeTemplate));
        WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(endpoint));

        if (string.IsNullOrEmpty(canonicalQuery))
        {
            buffer.WriteByte(0x00);
        }
        else
        {
            buffer.WriteByte(0x01);
            WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(canonicalQuery));
        }

        WriteLengthPrefixed(buffer, Encoding.ASCII.GetBytes(contentType));

        var headers = significantHeaders
            .Select(header => new KeyValuePair<string, string>(
                header.Key.Trim().ToLowerInvariant(),
                header.Value.Trim(' ', '\t')))
            .OrderBy(header => header.Key, StringComparer.Ordinal)
            .ToList();

        Span<byte> headerCount = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(headerCount, (ushort)headers.Count);
        buffer.Write(headerCount);

        foreach (var header in headers)
        {
            var name = Encoding.ASCII.GetBytes(header.Key);
            buffer.WriteByte((byte)name.Length);
            buffer.Write(name);
            WriteLengthPrefixed(buffer, Encoding.UTF8.GetBytes(header.Value));
        }

        if (canonicalBody.Length == 0)
        {
            buffer.WriteByte(0x00);
        }
        else
        {
            buffer.WriteByte(0x01);
            WriteLengthPrefixed(buffer, canonicalBody);
        }

        return buffer.ToArray();
    }

    private static void WriteLengthPrefixed(Stream stream, ReadOnlySpan<byte> value)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, value.Length);
        stream.Write(length);
        stream.Write(value);
    }

    private static byte[] Compute(
        string? query = null,
        string route = SyntheticEndpoint,
        string endpoint = SyntheticEndpoint,
        IReadOnlyList<KeyValuePair<string, string>>? headers = null,
        string body = "{\"name\":\"Test\"}")
    {
        var canonical = CanonicalJson.Canonicalize(Encoding.UTF8.GetBytes(body));

        return RequestFingerprint.Compute(
            "POST",
            route,
            endpoint,
            query,
            headers ?? Array.Empty<KeyValuePair<string, string>>(),
            canonical);
    }
}
