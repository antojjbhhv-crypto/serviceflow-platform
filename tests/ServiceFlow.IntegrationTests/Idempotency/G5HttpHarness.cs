using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using ServiceFlow.Application.Operations;
using ServiceFlow.Infrastructure.Identity;
using ServiceFlow.Infrastructure.Persistence;
using ServiceFlow.IntegrationTests.Persistence;

namespace ServiceFlow.IntegrationTests.Idempotency;

internal sealed class G5HttpHarness : IAsyncDisposable
{
    public const string AdminUserName = "g5-http-admin";
    public const string AdminPassword = "ServiceFlow!2026";

    private readonly DisposablePostgresDatabase _database;
    private readonly G5HttpApplicationFactory _factory;

    private G5HttpHarness(
        DisposablePostgresDatabase database,
        G5HttpApplicationFactory factory,
        Guid branchId,
        Guid adminUserId,
        G5HttpSession admin)
    {
        _database = database;
        _factory = factory;
        BranchId = branchId;
        AdminUserId = adminUserId;
        Admin = admin;
    }

    public string ConnectionString => _database.ConnectionString;

    public Guid BranchId { get; }

    public Guid AdminUserId { get; }

    public G5HttpSession Admin { get; }

    public G5LogCapture Logs => _factory.Logs;

    public int InventoryCalls => _factory.Inventory.Calls;

    public IServiceProvider Services => _factory.Services;

    public string AttachmentsPath => _factory.AttachmentsPath;

    public static async Task<G5HttpHarness> CreateAsync(
        string environmentName = "G5Testing",
        bool enableCustomerContactEndpoint = true)
    {
        var database = await DisposablePostgresDatabase.CreateAsync();
        var logs = new G5LogCapture();
        G5HttpApplicationFactory? factory = null;

        try
        {
            if (string.Equals(environmentName, "Production", StringComparison.OrdinalIgnoreCase))
            {
                await using var migrationContext = database.CreateContext();
                await migrationContext.Database.MigrateAsync();
            }

            factory = new G5HttpApplicationFactory(
                database.ConnectionString,
                logs,
                environmentName,
                enableCustomerContactEndpoint);
            var adminSession = new G5HttpSession(factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true
            }));
            await adminSession.AuthenticateAsync(AdminUserName, AdminPassword);
            var (branchId, adminUserId) = await ReadSeedIdsAsync(database.ConnectionString);

            return new G5HttpHarness(database, factory, branchId, adminUserId, adminSession);
        }
        catch
        {
            factory?.Dispose();
            await database.DisposeAsync();
            throw;
        }
    }

    public HttpClient CreateAnonymousClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    public async Task<G5HttpSession> SignInAsync(string userName, string password = AdminPassword)
    {
        var session = new G5HttpSession(_factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        }));

        try
        {
            await session.AuthenticateAsync(userName, password);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public async Task<G5LoginProbe> ProbeLoginAsync(string userName, string password)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        using var csrfResponse = await client.GetAsync("/api/v1/auth/csrf");
        csrfResponse.EnsureSuccessStatusCode();
        using var csrfDocument = JsonDocument.Parse(await csrfResponse.Content.ReadAsStringAsync());
        var csrfToken = csrfDocument.RootElement.GetProperty("token").GetString()
                        ?? throw new InvalidOperationException("The CSRF token is missing.");

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login");
        login.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", csrfToken);
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            userName,
            password,
            rememberMe = true
        })));
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        login.Content = content;

        int loginStatus;
        string loginBody;

        using (var response = await client.SendAsync(login))
        {
            loginStatus = (int)response.StatusCode;
            loginBody = await response.Content.ReadAsStringAsync();
        }

        int meStatus;
        string meBody;

        using (var meResponse = await client.GetAsync("/api/v1/auth/me"))
        {
            meStatus = (int)meResponse.StatusCode;
            meBody = await meResponse.Content.ReadAsStringAsync();
        }

        return new G5LoginProbe(loginStatus, loginBody, meStatus, meBody);
    }

    public async Task<Guid> CreateUserAsync(
        string userName,
        string roleName,
        string password = AdminPassword,
        bool grantBranchAccess = true)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ServiceFlowUser>>();
        var dbContext = scope.ServiceProvider.GetRequiredService<ServiceFlowDbContext>();

        var user = new ServiceFlowUser
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            Email = userName + "@example.test",
            DisplayName = userName,
            BranchId = BranchId,
            Status = "ACTIVE",
            LockoutEnabled = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Unable to create user: " + string.Join("; ", createResult.Errors.Select(error => error.Description)));
        }

        var roleResult = await userManager.AddToRoleAsync(user, roleName);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Unable to assign role: " + string.Join("; ", roleResult.Errors.Select(error => error.Description)));
        }

        if (grantBranchAccess)
        {
            dbContext.UserBranchAccess.Add(new UserBranchAccess
            {
                UserId = user.Id,
                BranchId = BranchId,
                AccessScope = null,
                GrantedAt = DateTimeOffset.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }

        return user.Id;
    }

    public async Task<int> CountAsync(string table)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT count(*)::int FROM {table}", connection);
        return (int)(await command.ExecuteScalarAsync() ?? 0);
    }

    public async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Admin.Dispose();
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private static async Task<(Guid BranchId, Guid UserId)> ReadSeedIdsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT branch.id, users.id
            FROM users
            INNER JOIN branches AS branch ON branch.id = users.branch_id
            WHERE users.user_name = @user_name
            """,
            connection);
        command.Parameters.AddWithValue("user_name", AdminUserName);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("The G5 HTTP seed user was not created.");
        }

        return (reader.GetGuid(0), reader.GetGuid(1));
    }
}

internal sealed class G5HttpSession : IDisposable
{
    private readonly HttpClient _client;

    public G5HttpSession(HttpClient client)
    {
        _client = client;
    }

    public string CsrfToken { get; private set; } = string.Empty;

    public async Task AuthenticateAsync(string userName, string password)
    {
        CsrfToken = await FetchCsrfTokenAsync();

        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login");
        login.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", CsrfToken);
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            userName,
            password,
            rememberMe = true
        })));
        content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        login.Content = content;

        using var response = await _client.SendAsync(login);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"Sign-in for '{userName}' failed with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        CsrfToken = await FetchCsrfTokenAsync();
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, bool includeCsrf = true)
    {
        if (includeCsrf)
        {
            request.Headers.TryAddWithoutValidation("X-CSRF-TOKEN", CsrfToken);
        }

        return await _client.SendAsync(request);
    }

    public async Task<HttpResponseMessage> GetAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        return await _client.SendAsync(request);
    }

    public static HttpRequestMessage CreatePost(
        string path,
        string body,
        string? key,
        string? contentType = "application/json",
        string? accept = "application/json")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));

        if (contentType is not null)
        {
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        request.Content = content;

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        if (accept is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept", accept);
        }

        return request;
    }

    private async Task<string> FetchCsrfTokenAsync()
    {
        using var response = await _client.GetAsync("/api/v1/auth/csrf");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("token").GetString()
               ?? throw new InvalidOperationException("The CSRF token is missing.");
    }

    public void Dispose() => _client.Dispose();
}

internal sealed record G5LoginProbe(int LoginStatus, string LoginBody, int MeStatus, string MeBody);

internal sealed class G5HttpApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString;
    private readonly G5LogCapture _logs;
    private readonly string _environmentName;
    private readonly bool _enableCustomerContactEndpoint;
    private readonly string _attachmentsPath =
        Path.Combine(Path.GetTempPath(), "serviceflow-attachments-tests", Guid.NewGuid().ToString("N"));
    private readonly InventoryClientSpy _inventory = new();

    public G5HttpApplicationFactory(
        string connectionString,
        G5LogCapture logs,
        string environmentName = "G5Testing",
        bool enableCustomerContactEndpoint = true)
    {
        _connectionString = connectionString;
        _logs = logs;
        _environmentName = environmentName;
        _enableCustomerContactEndpoint = enableCustomerContactEndpoint;
    }

    public G5LogCapture Logs => _logs;

    public InventoryClientSpy Inventory => _inventory;

    public string AttachmentsPath => _attachmentsPath;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environmentName);
        builder.UseSetting("Attachments:StoragePath", _attachmentsPath);
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ServiceFlow"] = _connectionString,
                ["Database:AutoMigrate"] = string.Equals(_environmentName, "Production", StringComparison.OrdinalIgnoreCase) ? "false" : "true",
                ["Authentication:SeedUserName"] = G5HttpHarness.AdminUserName,
                ["Authentication:SeedPassword"] = G5HttpHarness.AdminPassword,
                ["Authentication:SeedEmail"] = "g5-http-admin@example.test",
                ["Authentication:SeedDisplayName"] = "G5 HTTP Admin",
                ["Branches:SeedCode"] = "G5-HTTP",
                ["Branches:SeedName"] = "G5 HTTP Branch",
                ["Branches:SeedDisplayTimezone"] = "UTC",
                ["Features:CustomerContactEndpoint"] = _enableCustomerContactEndpoint ? "true" : "false",
                ["Attachments:StoragePath"] = _attachmentsPath
            });
        });
        builder.ConfigureServices(services =>
        {
            var inventoryDescriptors = services
                .Where(descriptor => descriptor.ServiceType == typeof(IInventoryClient))
                .ToList();
            foreach (var descriptor in inventoryDescriptors)
            {
                services.Remove(descriptor);
            }

            services.AddSingleton<IInventoryClient>(_inventory);

            var options = services.SingleOrDefault(descriptor =>
                descriptor.ServiceType == typeof(DbContextOptions<ServiceFlowDbContext>));
            if (options is not null)
            {
                services.Remove(options);
            }

            var optionConfigurations = services
                .Where(descriptor =>
                    descriptor.ServiceType.IsGenericType &&
                    descriptor.ServiceType.GetGenericTypeDefinition().Name == "IDbContextOptionsConfiguration`1" &&
                    descriptor.ServiceType.GenericTypeArguments[0] == typeof(ServiceFlowDbContext))
                .ToList();
            foreach (var descriptor in optionConfigurations)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ServiceFlowDbContext>((serviceProvider, dbOptions) =>
                dbOptions
                    .UseNpgsql(_connectionString, npgsql =>
                        npgsql.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
                    .UseApplicationServiceProvider(serviceProvider));
        });
        builder.ConfigureLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Trace);
            logging.AddProvider(new G5LogCaptureProvider(_logs));
        });
    }
}

internal sealed class InventoryClientSpy : IInventoryClient
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public Task<InventoryReservationResult> ReserveAsync(
        InventoryReservationRequest request,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        throw new InvalidOperationException("The inventory boundary must not be called before commit.");
    }

    public Task ReleaseAsync(string reservationId, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        throw new InvalidOperationException("The inventory boundary must not be called before commit.");
    }
}

internal sealed class G5LogCapture
{
    private readonly ConcurrentQueue<string> _entries = new();

    public int Count => _entries.Count;

    public string[] Snapshot() => _entries.ToArray();

    public void Write(string entry) => _entries.Enqueue(entry);
}

internal sealed class G5LogCaptureProvider : ILoggerProvider
{
    private readonly G5LogCapture _capture;

    public G5LogCaptureProvider(G5LogCapture capture)
    {
        _capture = capture;
    }

    public ILogger CreateLogger(string categoryName) => new CaptureLogger(_capture, categoryName);

    public void Dispose()
    {
    }

    private sealed class CaptureLogger : ILogger
    {
        private readonly G5LogCapture _capture;
        private readonly string _category;

        public CaptureLogger(G5LogCapture capture, string category)
        {
            _capture = capture;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var builder = new StringBuilder();
            builder.Append(logLevel).Append(' ').Append(_category).Append(": ").Append(formatter(state, exception));

            if (exception is not null)
            {
                builder.Append(" | ").Append(exception);
            }

            _capture.Write(builder.ToString());
        }
    }
}
