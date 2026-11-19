using System.Security.Cryptography;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace EasyExpenseTracker.IntegrationTests;

public class MigrationTests
{
    [Fact]
    public async Task Migrations_ApplyToEmptyDatabase_AndAllowSavingAnExpense()
    {
        const string image = "docker.io/library/postgres:18@sha256:e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42";

        await using var postgres = new PostgreSqlBuilder(image)
            .WithDatabase("eet_integration_tests")
            .WithPassword(RandomNumberGenerator.GetHexString(32))
            .WithCreateParameterModifier(parameters =>
            {
                var portBindings = parameters.HostConfig?.PortBindings
                ?? throw new InvalidOperationException("Brak mapowania portu testowego PostgreSQL.");

                var binding = portBindings.Values.Single().Single();
                binding.HostIP = "127.0.0.1";
            })
            .Build();

        await postgres.StartAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(postgres.GetConnectionString(), pg =>
                pg.MigrationsHistoryTable("__EFMigrationsHistory", "eet_migrations"))
            .Options;

        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();

        Assert.Equal(
            db.Database.GetMigrations().ToArray(),
            (await db.Database.GetAppliedMigrationsAsync()).ToArray());

        var userId = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = userId, UserName = "test-migracji" });

        var expense = new Expense
        {
            UserId = userId,
            Description = "Testowy wydatek",
            OccurredOn = new DateOnly(2026, 11, 12),
            Amount = 12.50m,
            Category = ExpenseCategory.Food
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync();

        await using var readDb = new ApplicationDbContext(options);
        var saved = await readDb.Expenses.SingleAsync(item => item.Id == expense.Id);

        Assert.Equal(userId, saved.UserId);
        Assert.Equal(12.50m, saved.Amount);
        Assert.Equal(ExpenseCategory.Food, saved.Category);
    }
}
