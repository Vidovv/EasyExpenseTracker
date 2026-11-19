using System.Security.Claims;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;
using EasyExpenseTracker.Web.Pages.Expenses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EasyExpenseTracker.IntegrationTests;

public sealed class PostgreSqlTests : IAsyncLifetime
{
    private readonly PostgreSqlTestDatabase _database = new();

    public Task InitializeAsync() => _database.StartAsync();

    public Task DisposeAsync() => _database.DisposeAsync().AsTask();

    [Fact]
    public async Task Migrations_ApplyToEmptyDatabase_AndAllowSavingAnExpense()
    {
        await using var db = _database.CreateContext();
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

        await using var readDb = _database.CreateContext();
        var saved = await readDb.Expenses.SingleAsync(item => item.Id == expense.Id);

        Assert.Equal(userId, saved.UserId);
        Assert.Equal(12.50m, saved.Amount);
        Assert.Equal(ExpenseCategory.Food, saved.Category);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Database_RejectsNonPositiveAmounts(int amount)
    {
        await using var db = _database.CreateContext();
        var userId = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = userId, UserName = "test-kwoty" });
        await db.SaveChangesAsync();

        db.Expenses.Add(new Expense
        {
            UserId = userId,
            Description = "Wydatek testowy",
            OccurredOn = new DateOnly(2026, 11, 12),
            Amount = amount
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresError = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.CheckViolation, postgresError.SqlState);
        Assert.Equal("CHK_Expenses_Amount_Positive", postgresError.ConstraintName);
    }

    [Fact]
    public async Task Database_RejectsAnExpenseWithoutAnExistingOwner()
    {
        await using var db = _database.CreateContext();
        db.Expenses.Add(new Expense
        {
            UserId = Guid.NewGuid(),
            Description = "Wydatek bez właściciela",
            OccurredOn = new DateOnly(2026, 11, 12),
            Amount = 10m
        });

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgresError = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgresError.SqlState);
        Assert.Equal("FK_Expenses_AspNetUsers_UserId", postgresError.ConstraintName);
    }

    [Fact]
    public async Task ExpenseHandlers_OnlyExposeExpensesToTheirOwner()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ApplicationDbContext>(_ => _database.CreateContext());
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<ApplicationDbContext>();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var ownerId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        db.Users.AddRange(
            new ApplicationUser { Id = ownerId, UserName = "test-wlasciciel" },
            new ApplicationUser { Id = otherId, UserName = "test-drugie-konto" });

        var expense = new Expense
        {
            UserId = ownerId,
            OccurredOn = new DateOnly(2026, 11, 12),
            Description = "Wydatek właściciela",
            Amount = 10m,
            Category = ExpenseCategory.Food
        };
        db.Expenses.Add(expense);
        await db.SaveChangesAsync();

        var ownerList = new IndexModel(db, users) { PageContext = PageFor(ownerId) };
        Assert.IsType<PageResult>(await ownerList.OnGetAsync());
        Assert.Equal(expense.Id, Assert.Single(ownerList.Expenses).Id);

        var otherList = new IndexModel(db, users) { PageContext = PageFor(otherId) };
        Assert.IsType<PageResult>(await otherList.OnGetAsync());
        Assert.Empty(otherList.Expenses);

        var edit = new EditModel(db, users) { PageContext = PageFor(otherId) };
        Assert.IsType<NotFoundResult>(await edit.OnGetAsync(expense.Id));

        edit.Input = new ExpenseInput
        {
            OccurredOn = new DateOnly(2026, 11, 13),
            Description = "Zmieniony opis",
            Amount = "20,00",
            Category = ExpenseCategory.Other
        };
        Assert.IsType<NotFoundResult>(await edit.OnPostAsync(expense.Id));

        var delete = new DeleteModel(db, users) { PageContext = PageFor(otherId) };
        Assert.IsType<NotFoundResult>(await delete.OnGetAsync(expense.Id));
        Assert.IsType<NotFoundResult>(await delete.OnPostAsync(expense.Id));

        var saved = await db.Expenses.AsNoTracking().SingleAsync(item => item.Id == expense.Id);
        Assert.Equal(ownerId, saved.UserId);
        Assert.Equal(new DateOnly(2026, 11, 12), saved.OccurredOn);
        Assert.Equal("Wydatek właściciela", saved.Description);
        Assert.Equal(10m, saved.Amount);
        Assert.Equal(ExpenseCategory.Food, saved.Category);
    }

    private static PageContext PageFor(Guid userId)
    {
        var claim = new Claim(ClaimTypes.NameIdentifier, userId.ToString());
        var identity = new ClaimsIdentity([claim], "Test");
        return new PageContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }
}
