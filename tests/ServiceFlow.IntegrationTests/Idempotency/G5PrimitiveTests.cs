using System.Text;
using ServiceFlow.Infrastructure.Idempotency;
using Xunit;

namespace ServiceFlow.IntegrationTests.Idempotency;

public sealed class G5PrimitiveTests
{
    private static readonly byte[] BodyVector1 =
        Encoding.UTF8.GetBytes("""{"code":"CAT-1","name":"Test"}""");

    private static readonly byte[] BodyVector2 =
        Encoding.UTF8.GetBytes("""{"name":"Пример"}""");

    [Fact]
    public void Fingerprint_matches_vector_1()
    {
        var canonical = CanonicalJson.Canonicalize(BodyVector1);

        var fingerprint = RequestFingerprint.Compute(
            "POST",
            "/api/v1/equipment/categories",
            "/api/v1/equipment/categories",
            canonicalQuery: null,
            Array.Empty<KeyValuePair<string, string>>(),
            canonical);

        Assert.Equal(
            "0fe536affd232181c98981a7602c4a24714bba7d46f0e973fde90ab9e57eadbe",
            Convert.ToHexString(fingerprint).ToLowerInvariant());
    }

    [Fact]
    public void Fingerprint_matches_vector_2()
    {
        var canonical = CanonicalJson.Canonicalize(BodyVector2);

        var fingerprint = RequestFingerprint.Compute(
            "POST",
            "/api/v1/example/query-create",
            "/api/v1/example/query-create",
            "b=2&a=1",
            new[] { new KeyValuePair<string, string>("if-match", "\"v1\"") },
            canonical);

        Assert.Equal(
            "a005d4d3dc5869832b6f25acb6db571959429c2058853c4407dfddf0cd0b23b4",
            Convert.ToHexString(fingerprint).ToLowerInvariant());
    }

    [Fact]
    public void Lock_key_matches_vector_1()
    {
        var key = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "POST",
            "/api/v1/equipment/categories",
            Enumerable.Repeat((byte)0xAA, 32).ToArray());

        Assert.Equal(7423399332207412271L, key);
    }

    [Fact]
    public void Lock_key_matches_vector_2()
    {
        var key = IdempotencyLockKey.Compute(
            G5Scope.Global,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            null,
            "POST",
            "/api/v1/equipment/categories",
            Enumerable.Repeat((byte)0xBB, 32).ToArray());

        Assert.Equal(8928745649412515404L, key);
    }

    [Fact]
    public void Lock_key_matches_vector_3()
    {
        var key = IdempotencyLockKey.Compute(
            G5Scope.Global,
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            null,
            "POST",
            "/api/v1/equipment/categories",
            Enumerable.Repeat((byte)0x01, 32).ToArray());

        Assert.Equal(-8799411198807241325L, key);
    }

    [Fact]
    public void Lock_key_matches_vector_4()
    {
        var key = IdempotencyLockKey.Compute(
            G5Scope.Branch,
            Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
            Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"),
            "POST",
            "/api/v1/equipment/categories",
            Enumerable.Range(0x00, 0x20).Select(value => (byte)value).ToArray());

        Assert.Equal(-1175338262698114477L, key);
    }


    [Theory]
    [InlineData("0.5", "0.5")]
    [InlineData("0.12", "0.12")]
    [InlineData("0.001", "0.001")]
    [InlineData("0.000001", "0.000001")]
    [InlineData("0.0000001", "1e-7")]
    [InlineData("1e21", "1e+21")]
    [InlineData("1e20", "100000000000000000000")]
    [InlineData("-0", "0")]
    [InlineData("123.45", "123.45")]
    [InlineData("-0.5", "-0.5")]
    public void Canonical_json_matches_rfc8785_numbers(string input, string expected)
    {
        var body = Encoding.UTF8.GetBytes($"{{\"n\":{input}}}");

        var canonical = Encoding.UTF8.GetString(CanonicalJson.Canonicalize(body));

        Assert.Equal($"{{\"n\":{expected}}}", canonical);
    }
    [Fact]
    public void Canonical_json_rejects_duplicate_properties()
    {
        var body = Encoding.UTF8.GetBytes("""{"a":1,"a":2}""");

        Assert.Throws<G5Exception>(() => CanonicalJson.Canonicalize(body));
    }

    [Fact]
    public void Idempotency_key_rejects_commas_and_short_values()
    {
        Assert.Throws<G5Exception>(() => IdempotencyKey.ComputeHash("short"));
        Assert.Throws<G5Exception>(() => IdempotencyKey.ComputeHash("abcdefghijklmnop,qrstuvwx"));
    }
}
