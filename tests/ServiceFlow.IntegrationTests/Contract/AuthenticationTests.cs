using System.Net;
using System.Text;
using System.Text.Json;
using ServiceFlow.IntegrationTests.Idempotency;
using ServiceFlow.IntegrationTests.Persistence;
using Xunit;

namespace ServiceFlow.IntegrationTests.Contract;

public sealed class AuthenticationTests
{
    [PostgresFact]
    public async Task Login_with_valid_csrf_returns_roles_and_authenticated_me()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        var userId = await harness.CreateUserAsync("s1-login-user", "Dispatcher");

        var probe = await harness.ProbeLoginAsync("s1-login-user", G5HttpHarness.AdminPassword);

        Assert.Equal(200, probe.LoginStatus);
        Assert.Equal(200, probe.MeStatus);

        using var login = JsonDocument.Parse(probe.LoginBody);
        Assert.Equal(userId.ToString(), login.RootElement.GetProperty("userId").GetString());
        Assert.Equal("s1-login-user", login.RootElement.GetProperty("userName").GetString());
        Assert.Equal("s1-login-user", login.RootElement.GetProperty("displayName").GetString());
        Assert.Contains("Dispatcher", ReadStrings(login.RootElement.GetProperty("roles")));

        using var me = JsonDocument.Parse(probe.MeBody);
        Assert.Equal(userId.ToString(), me.RootElement.GetProperty("userId").GetString());
        Assert.Equal("s1-login-user", me.RootElement.GetProperty("userName").GetString());
        Assert.Contains("Dispatcher", ReadStrings(me.RootElement.GetProperty("roles")));
    }

    [PostgresFact]
    public async Task Failed_login_returns_401_unauthorized_error_and_no_session()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        await harness.CreateUserAsync("s1-login-fail", "Dispatcher");

        var probe = await harness.ProbeLoginAsync("s1-login-fail", "WrongPassword!2026");

        Assert.Equal(401, probe.LoginStatus);
        Assert.Equal(401, probe.MeStatus);

        using var login = JsonDocument.Parse(probe.LoginBody);
        Assert.Equal("unauthorized", login.RootElement.GetProperty("error").GetProperty("code").GetString());
        using var me = JsonDocument.Parse(probe.MeBody);
        Assert.Equal("unauthorized", me.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [PostgresFact]
    public async Task Logout_requires_authenticated_session_and_clears_it()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        await harness.CreateUserAsync("s1-logout-user", "Dispatcher");
        using var session = await harness.SignInAsync("s1-logout-user");

        using (var before = await session.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        using (var logout = await session.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout")))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        using (var after = await session.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
            using var document = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
            Assert.Equal("unauthorized", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }

    [PostgresFact]
    public async Task Csrf_token_is_renewed_after_login_and_unsafe_request_without_valid_token_is_rejected()
    {
        await using var harness = await G5HttpHarness.CreateAsync();
        await harness.CreateUserAsync("s1-csrf-user", "Dispatcher");

        using var client = harness.CreateAnonymousClient();
        var anonymousToken = await FetchCsrfTokenAsync(client);
        using (var login = await LoginAsync(client, "s1-csrf-user", G5HttpHarness.AdminPassword, anonymousToken))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var authenticatedToken = await FetchCsrfTokenAsync(client);
        Assert.NotEqual(anonymousToken, authenticatedToken);

        using (var withoutToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout"))
        using (var rejected = await client.SendAsync(withoutToken))
        {
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            using var document = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            Assert.Equal("validation_error", document.RootElement.GetProperty("error").GetProperty("code").GetString());
        }

        using (var oldToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout"))
        {
            oldToken.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", anonymousToken);
            using var rejectedOld = await client.SendAsync(oldToken);
            Assert.Equal(HttpStatusCode.BadRequest, rejectedOld.StatusCode);
        }

        using (var me = await client.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        using (var logout = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout"))
        {
            logout.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", authenticatedToken);
            using var ok = await client.SendAsync(logout);
            Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        }

        using (var me = await client.GetAsync("/api/v1/auth/me"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        }
    }

    private static string[] ReadStrings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString() ?? string.Empty).ToArray();

    private static async Task<string> FetchCsrfTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString()
               ?? throw new InvalidOperationException("The CSRF token is missing.");
    }

    private static async Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string userName,
        string password,
        string csrfToken)
    {
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login");
        login.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", csrfToken);
        login.Content = new StringContent(
            JsonSerializer.Serialize(new { userName, password, rememberMe = false }),
            Encoding.UTF8,
            "application/json");
        return await client.SendAsync(login);
    }
}
