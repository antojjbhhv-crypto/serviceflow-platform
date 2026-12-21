using Microsoft.EntityFrameworkCore;
using Npgsql;
using ServiceFlow.Infrastructure.Persistence;

namespace ServiceFlow.IntegrationTests.Persistence;

internal sealed class DisposablePostgresDatabase : IAsyncDisposable
{
    private readonly string _adminConnectionString;
    private readonly string _databaseName;

    private DisposablePostgresDatabase(string adminConnectionString, string databaseName)
    {
        _adminConnectionString = adminConnectionString;
        _databaseName = databaseName;
        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString)
        {
            Database = databaseName
        }.ConnectionString;
    }

    public string ConnectionString { get; }

    public static async Task<DisposablePostgresDatabase> CreateAsync()
    {
        var adminConnectionString = Environment.GetEnvironmentVariable("SERVICEFLOW_CONNECTION");

        if (string.IsNullOrWhiteSpace(adminConnectionString))
        {
            throw new InvalidOperationException(
                "SERVICEFLOW_CONNECTION must be set to run PostgreSQL integration tests.");
        }

        var database = new DisposablePostgresDatabase(
            adminConnectionString,
            $"serviceflow_test_{Guid.NewGuid():N}");

        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{database._databaseName}\"", connection);
        await command.ExecuteNonQueryAsync();

        return database;
    }

    public ServiceFlowDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ServiceFlowDbContext>()
            .UseNpgsql(ConnectionString, builder =>
                builder.MigrationsAssembly(typeof(ServiceFlowDbContext).Assembly.FullName))
            .UseApplicationServiceProvider(IdentityModelServiceProvider.Instance)
            .Options;

        return new ServiceFlowDbContext(options);
    }

    public async ValueTask DisposeAsync()
    {
        using (var poolConnection = new NpgsqlConnection(ConnectionString))
        {
            NpgsqlConnection.ClearPool(poolConnection);
        }

        await using var connection = new NpgsqlConnection(_adminConnectionString);
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)",
            connection);
        await command.ExecuteNonQueryAsync();
    }
}
