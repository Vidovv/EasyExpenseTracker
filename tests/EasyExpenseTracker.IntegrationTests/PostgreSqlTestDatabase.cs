using System.Security.Cryptography;
using EasyExpenseTracker.Web;
using EasyExpenseTracker.Web.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace EasyExpenseTracker.IntegrationTests;

internal sealed class PostgreSqlTestDatabase : IAsyncDisposable
{
    private const string Image = "docker.io/library/postgres:18@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image)
        .WithDatabase("eet_integration_tests")
        .WithPassword(RandomNumberGenerator.GetHexString(32))
        .WithCreateParameterModifier(parameters =>
        {
            var portBindings = parameters.HostConfig?.PortBindings
                ?? throw new InvalidOperationException("Missing PostgreSQL test port mapping.");

            portBindings.Values.Single().Single().HostIP = "127.0.0.1";
        })
        .Build();

    private NpgsqlDataSource? _dataSource;

    public NpgsqlDataSource DataSource => _dataSource
        ?? throw new InvalidOperationException("The test database has not started.");

    public async Task StartAsync()
    {
        await _container.StartAsync();
        _dataSource = NpgsqlDataSource.Create(_container.GetConnectionString());

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>();
        ApplicationSetup.ConfigureDatabase(options, DataSource);
        return new ApplicationDbContext(options.Options);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_dataSource is not null)
            {
                await _dataSource.DisposeAsync();
            }
        }
        finally
        {
            await _container.DisposeAsync();
        }
    }
}
