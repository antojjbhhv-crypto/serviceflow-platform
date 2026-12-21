using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using ServiceFlow.Api.Audit;
using ServiceFlow.Api.Authentication;
using ServiceFlow.Api.Composition;
using ServiceFlow.Api.Errors;
using ServiceFlow.Api.Equipment;
using ServiceFlow.Api.Health;
using ServiceFlow.Api.Idempotency;
using ServiceFlow.Api.OpenApi;
using ServiceFlow.Api.Operations;
using ServiceFlow.Api.RateLimiting;
using ServiceFlow.Domain.Operations;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Application.Abstractions.Context;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.Integration.OneC;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter<ServicePriority>()));
builder.Services.AddServiceFlow();
builder.Services.AddScoped<DatabaseHealthCheck>();
builder.Services.AddRateLimiter(options => ServiceFlowRateLimiting.Configure(options, builder.Configuration));
builder.Services.AddServiceFlowPersistence(builder.Configuration);
builder.Services.AddOneCIntegration(
    builder.Configuration["OneC:BaseUrl"],
    builder.Configuration["OneC:Token"],
    builder.Configuration.GetValue<int?>("OneC:TimeoutSeconds") ?? 10);
builder.Services.AddHostedService<IdempotencyCleanupService>();
builder.Services.AddHostedService<AuditRetentionService>();

var app = builder.Build();

// Explicit one-shot migration mode for operator-controlled schema changes.
// It exits before Identity seeding, HTTP middleware and endpoint startup.
if (args.Any(argument => string.Equals(argument, "--migrate-only", StringComparison.Ordinal)))
{
    using var migrationScope = app.Services.CreateScope();
    var dbContext = migrationScope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
    await dbContext.Database.MigrateAsync();
    return;
}

// Automatic migration remains available for isolated tests/local development only.
// The supplied Compose API service sets Database:AutoMigrate=false and uses the
// explicit `migrate` service instead.
if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
{
    if (app.Environment.IsProduction())
    {
        throw new InvalidOperationException(
            "Automatic database migrations are disabled in Production. Run the explicit --migrate-only operation after the required data audit and backup.");
    }

    using var migrationScope = app.Services.CreateScope();
    var dbContext = migrationScope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();
    await dbContext.Database.MigrateAsync();
}

await IdentitySeeder.SeedAsync(app.Services, app.Configuration);

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseMiddleware<G5BodyCaptureMiddleware>();
app.UseMiddleware<CsrfMiddleware>();
app.UseMiddleware<G5RequestGuardMiddleware>();

app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains("ready")
});
app.MapEquipmentEndpoints();
app.MapOperationsEndpoints(app.Configuration, app.Environment);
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

    var roles = await userManager.GetRolesAsync(user);

    return Results.Ok(new
    {
        userId = user.Id,
        userName = user.UserName,
        displayName = user.DisplayName,
        roles
    });
}).AllowAnonymous()
    .RequireRateLimiting(ServiceFlowRateLimiting.LoginPolicyName);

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
