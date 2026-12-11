namespace ServiceFlow.Api.Authentication;

public sealed record LoginRequest(string UserName, string Password, bool RememberMe = false);
