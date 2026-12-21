using System.Net;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5HttpRequestValidationTests
{
    [PostgresFact]
    public async Task Content_type_case_and_whitespace_normalize_identically()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());
        const string key = "g5-content-type-000001";

        byte[] firstBody;

        using (var first = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   key,
                   contentType: "Application/JSON; charset=UTF-8")))
        {
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            firstBody = await first.Content.ReadAsByteArrayAsync();
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   key,
                   contentType: "application/json ;\tCHARSET=utf-8")))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            Assert.Equal(firstBody, await replay.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));

        using (var withoutCharset = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   CustomerBody(NewTag()),
                   "g5-content-type-000002",
                   contentType: "APPLICATION/JSON")))
        {
            Assert.Equal(HttpStatusCode.Created, withoutCharset.StatusCode);
        }

        Assert.Equal(2, await harness.CountAsync("customers"));
        Assert.Equal(2, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Non_utf8_charset_is_rejected_with_415_without_capturing_the_key()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var latin1 = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-charset-latin1-0001",
                   contentType: "application/json; charset=iso-8859-1")))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, latin1.StatusCode);
            Assert.Equal("unsupported_media_type", await ReadErrorCodeAsync(latin1));
        }

        using (var utf16 = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-charset-utf16-00001",
                   contentType: "application/json; charset=utf-16")))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, utf16.StatusCode);
        }

        using (var withoutKey = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   key: null,
                   contentType: "application/json; charset=windows-1251")))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, withoutKey.StatusCode);
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var utf8 = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-charset-utf8-000001",
                   contentType: "application/json; charset=utf-8")))
        {
            Assert.Equal(HttpStatusCode.Created, utf8.StatusCode);
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Unsupported_accept_is_rejected_with_406_before_key_capture()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var html = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-accept-html-000001",
                   accept: "text/html")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, html.StatusCode);
            Assert.Equal("not_acceptable", await ReadErrorCodeAsync(html));
        }

        using (var invalidKey = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "short",
                   accept: "application/xml")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, invalidKey.StatusCode);
        }

        using (var combined = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-accept-mixed-00001",
                   accept: "application/json, text/html")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, combined.StatusCode);
        }

        using (var wildcard = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-accept-wildcard-001",
                   accept: "*/*")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, wildcard.StatusCode);
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var accepted = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-accept-html-000001",
                   accept: "application/json")))
        {
            Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        }

        using (var withoutAccept = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   CustomerBody(NewTag()),
                   "g5-accept-none-000001",
                   accept: null)))
        {
            Assert.Equal(HttpStatusCode.Created, withoutAccept.StatusCode);
        }

        Assert.Equal(2, await harness.CountAsync("customers"));
        Assert.Equal(2, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Accept_quality_zero_is_rejected_with_406_and_positive_quality_is_accepted()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var zero = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-accept-quality-zero", accept: "application/json;q=0")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, zero.StatusCode);
            Assert.Equal("not_acceptable", await ReadErrorCodeAsync(zero));
        }

        using (var zeroDecimal = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-accept-quality-zerod", accept: "application/json;q=0.0")))
        {
            Assert.Equal(HttpStatusCode.NotAcceptable, zeroDecimal.StatusCode);
            Assert.Equal("not_acceptable", await ReadErrorCodeAsync(zeroDecimal));
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var half = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), "g5-accept-quality-half", accept: "application/json;q=0.5")))
        {
            Assert.Equal(HttpStatusCode.Created, half.StatusCode);
        }

        using (var one = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), "g5-accept-quality-one-1", accept: "application/json;q=1.0")))
        {
            Assert.Equal(HttpStatusCode.Created, one.StatusCode);
        }

        using (var plain = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), "g5-accept-quality-plain", accept: "application/json")))
        {
            Assert.Equal(HttpStatusCode.Created, plain.StatusCode);
        }

        Assert.Equal(3, await harness.CountAsync("customers"));
        Assert.Equal(3, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Query_on_g5_endpoint_is_rejected_with_400_and_captures_no_key()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var query = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers?x=1",
                   body,
                   "g5-query-00000000001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, query.StatusCode);
            Assert.Equal("validation_error", await ReadErrorCodeAsync(query));
        }

        using (var globalQuery = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/equipment/categories?foo=bar",
                   CategoryBody("G5-QUERY-CATEGORY"),
                   "g5-query-00000000002")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, globalQuery.StatusCode);
            Assert.Equal("validation_error", await ReadErrorCodeAsync(globalQuery));
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("equipment_categories"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var clean = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers",
                   body,
                   "g5-query-00000000001")))
        {
            Assert.Equal(HttpStatusCode.Created, clean.StatusCode);
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Idempotency_key_length_characters_and_ows_are_validated_and_raw_key_is_not_logged()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var shortKey = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, new string('k', 15))))
        {
            Assert.Equal(HttpStatusCode.BadRequest, shortKey.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(shortKey));
        }

        using (var longKey = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, new string('n', 129))))
        {
            Assert.Equal(HttpStatusCode.BadRequest, longKey.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(longKey));
        }

        using (var internalSpace = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5 key with space 0001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, internalSpace.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(internalSpace));
        }

        using (var control = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-key-\u0001-control-001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, control.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(control));
        }

        using (var nonAscii = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-ключ-000000000001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, nonAscii.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(nonAscii));
        }

        using (var missing = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, key: null)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            Assert.Equal("idempotency_key_required", await ReadErrorCodeAsync(missing));
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var sixteen = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), new string('k', 16))))
        {
            Assert.Equal(HttpStatusCode.Created, sixteen.StatusCode);
        }

        using (var oneHundredTwentyEight = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), new string('m', 128))))
        {
            Assert.Equal(HttpStatusCode.Created, oneHundredTwentyEight.StatusCode);
        }

        Assert.Equal(2, await harness.CountAsync("customers"));
        Assert.Equal(2, await harness.CountAsync("client_idempotency_records"));

        var owsBody = CustomerBody(NewTag());

        using (var padded = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", owsBody, "   g5-ows-trimmed-000001 \t ")))
        {
            Assert.Equal(HttpStatusCode.Created, padded.StatusCode);
        }

        using (var trimmedReplay = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", owsBody, "g5-ows-trimmed-000001")))
        {
            Assert.Equal(HttpStatusCode.Created, trimmedReplay.StatusCode);
            Assert.Equal("true", Assert.Single(trimmedReplay.Headers.GetValues("Idempotency-Replayed")));
        }

        Assert.Equal(3, await harness.CountAsync("customers"));
        Assert.Equal(3, await harness.CountAsync("client_idempotency_records"));

        var rawKey = "g5-raw-secret-key-" + NewTag();

        using (var raw = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", CustomerBody(NewTag()), rawKey)))
        {
            Assert.Equal(HttpStatusCode.Created, raw.StatusCode);
        }

        var logEntries = harness.Logs.Snapshot();
        Assert.NotEmpty(logEntries);
        Assert.DoesNotContain(logEntries, entry => entry.Contains(rawKey, StringComparison.Ordinal));

        Assert.Equal(4, await harness.CountAsync("customers"));
        Assert.Equal(4, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Two_idempotency_key_headers_are_rejected_while_ows_is_trimmed()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        var twoHeaders = G5HttpSession.CreatePost("/api/v1/customers", body, key: null);
        twoHeaders.Headers.TryAddWithoutValidation(
            "Idempotency-Key",
            new[] { "g5-two-headers-key-001", "g5-two-headers-key-002" });

        using (var response = await harness.Admin.SendAsync(twoHeaders))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(response));
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var padded = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "  g5-ows-header-0000001  ")))
        {
            Assert.Equal(HttpStatusCode.Created, padded.StatusCode);
        }

        using (var replay = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-ows-header-0000001")))
        {
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        }

        using (var internalSpace = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-ows-internal 00000001")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, internalSpace.StatusCode);
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    [PostgresFact]
    public async Task Comma_in_key_and_proxy_joined_headers_are_rejected()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var body = CustomerBody(NewTag());

        using (var comma = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-comma-in-key-000001,extra")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, comma.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(comma));
        }

        using (var proxyJoined = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-proxy-key-0000000001, g5-proxy-key-0000000002")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, proxyJoined.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(proxyJoined));
        }

        var twoHeaders = G5HttpSession.CreatePost("/api/v1/customers", body, key: null);
        twoHeaders.Headers.TryAddWithoutValidation(
            "Idempotency-Key",
            new[] { "g5-proxy-key-0000000001", "g5-proxy-key-0000000002" });

        using (var two = await harness.Admin.SendAsync(twoHeaders))
        {
            Assert.Equal(HttpStatusCode.BadRequest, two.StatusCode);
            Assert.Equal("idempotency_key_invalid", await ReadErrorCodeAsync(two));
        }

        Assert.Equal(0, await harness.CountAsync("customers"));
        Assert.Equal(0, await harness.CountAsync("client_idempotency_records"));

        using (var control = await harness.Admin.SendAsync(G5HttpSession.CreatePost(
                   "/api/v1/customers", body, "g5-comma-in-key-000001.extra")))
        {
            Assert.Equal(HttpStatusCode.Created, control.StatusCode);
        }

        Assert.Equal(1, await harness.CountAsync("customers"));
        Assert.Equal(1, await harness.CountAsync("client_idempotency_records"));
    }

    internal static string NewTag() => Guid.NewGuid().ToString("N")[..12];

    internal static string CustomerBody(string tag) => JsonSerializer.Serialize(new
    {
        name = "G5 HTTP Customer " + tag,
        contactPerson = "Owner",
        phone = "+971-50-000-0000",
        email = $"g5-http-{tag}@example.test",
        address = "Test address"
    });

    internal static string CategoryBody(string code) => JsonSerializer.Serialize(new
    {
        parentId = (Guid?)null,
        code,
        name = "G5 HTTP Category " + code
    });

    internal static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty("error", out var error) &&
               error.TryGetProperty("code", out var code)
            ? code.GetString()
            : null;
    }
}
