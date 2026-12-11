using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using ServiceFlow.Api.Authentication;
using ServiceFlow.Api.Composition;
using ServiceFlow.Api.Errors;
using ServiceFlow.Api.OpenApi;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddServiceFlow();
builder.Services.AddServiceFlowPersistence(builder.Configuration);

var app = builder.Build();

await IdentitySeeder.SeedAsync(app.Services, app.Configuration);

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<CsrfMiddleware>();

app.MapHealthChecks("/health");
app.MapGet("/openapi/v1.json", () => Results.Text(OpenApiSkeleton.Json, "application/json"));

app.MapGet("/api/v1/auth/csrf", (IAntiforgery antiforgery, HttpContext context) =>
{
    var tokens = antiforgery.GetAndStoreTokens(context);
    return Results.Ok(new { token = tokens.RequestToken });
}).AllowAnonymous();

app.MapPost("/api/v1/auth/login", async (
    LoginRequest request,
    SignInManager<ServiceFlowUser> signInManager,
    UserManager<ServiceFlowUser> userManager,
    HttpContext context) =>
{
    var user = await userManager.FindByNameAsync(request.UserName);

    if (user is null)
    {
        return Results.Json(
            ApiErrorFactory.Unauthorized("Invalid credentials.", context.TraceIdentifier),
            statusCode: StatusCodes.Status401Unauthorized);
    }

    var result = await signInManager.PasswordSignInAsync(user, request.Password, request.RememberMe, true);

    if (!result.Succeeded)
    {
        return Results.Json(
            ApiErrorFactory.Unauthorized("Invalid credentials.", context.TraceIdentifier),
            statusCode: result.IsLockedOut ? StatusCodes.Status423Locked : StatusCodes.Status401Unauthorized);
    }

    return Results.Ok(new
    {
        userId = user.Id,
        userName = user.UserName,
        displayName = user.DisplayName,
        roles = user.Roles
    });
}).AllowAnonymous();

app.MapPost("/api/v1/auth/logout", async (SignInManager<ServiceFlowUser> signInManager) =>
{
    await signInManager.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/v1/auth/me", (ICurrentUser currentUser, HttpContext context) =>
{
    if (!currentUser.IsAuthenticated)
    {
        return Results.Json(
            ApiErrorFactory.Unauthorized("Authentication is required.", context.TraceIdentifier),
            statusCode: StatusCodes.Status401Unauthorized);
    }

    return Results.Ok(new
    {
        userId = currentUser.UserId,
        userName = context.User.Identity?.Name,
        roles = currentUser.Roles
    });
}).RequireAuthorization();

app.Run();

public partial class Program;
