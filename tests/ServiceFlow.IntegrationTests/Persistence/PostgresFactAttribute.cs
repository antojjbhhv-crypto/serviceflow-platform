namespace ServiceFlow.IntegrationTests.Persistence;

[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SERVICEFLOW_CONNECTION")))
        {
            Skip = "SERVICEFLOW_CONNECTION is not configured; PostgreSQL integration test skipped.";
        }
    }
}
