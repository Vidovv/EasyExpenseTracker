using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EasyExpenseTracker.Web;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Npgsql;

namespace EasyExpenseTracker.IntegrationTests;

public sealed class ApplicationHttpTests : IAsyncLifetime
{
    private const string RegisterPath = "/Account/Register";
    private const string LoginPath = "/Account/Login";
    private const string ExpensesPath = "/Expenses";
    private const string CreateExpensePath = "/Expenses/Create";
    private const string BankImportPath = "/Expenses/Import";
    private const string BankImportSavePath = BankImportPath + "?handler=Save";
    private const string BankTransactionsPath = "/Expenses/BankTransactions";
    private const string SavingsPath = "/Savings";
    private const string SavingsPlanPath = "/Savings/Plan";
    private const string BankCsvHeader = "#Data operacji;#Opis operacji;#Rachunek;#Kategoria;#Kwota";
    private const string BankCsv = BankCsvHeader + "\n" + """
        2026-11-03;Wpływ testowy;Konto testowe;Wpływy;100,00 PLN
        2026-11-05;Obciążenie testowe;Konto testowe;Żywność;-12,34 PLN
        """;
    private const string LogoutPath = "/?handler=Logout";
    private const string AntiforgeryField = "__RequestVerificationToken";
    private const string Email = "wlasciciel@example.test";
    private const string LoginFailure = "Nie udało się zalogować. Sprawdź wpisane dane";

    private readonly PostgreSqlTestDatabase _database = new();
    private readonly CapturedLogs _logs = new();
    private readonly TestClock _clock = new();
    private readonly ImportSaveBarrier _importSaves = new();
    private WebApplication? _app;
    private NpgsqlDataSource? _applicationDataSource;

    public async Task InitializeAsync()
    {
        await _database.StartAsync();
        _applicationDataSource = await _database.CreateApplicationDataSourceAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(ApplicationSetup).Assembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = "Testing"
        });

        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(_logs);
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton<TimeProvider>(_clock);
        ApplicationSetup.AddServices(builder.Services, _applicationDataSource);
        builder.Services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(_importSaves));
        builder.Services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme,
            options => options.TimeProvider = _clock);

        _app = builder.Build();
        ApplicationSetup.ConfigurePipeline(_app, identityEnabled: true);
        await _app.StartAsync();
    }

    public async Task DisposeAsync()
    {
        try
        {
            if (_app is not null)
            {
                await _app.DisposeAsync();
            }
        }
        finally
        {
            try
            {
                if (_applicationDataSource is not null)
                    await _applicationDataSource.DisposeAsync();
            }
            finally
            {
                await _database.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Account_RegistersSignsInWithSecureCookieAndSignsOut()
    {
        using var client = CreateClient();
        var password = NewPassword();
        await RegisterAsync(client, password);

        await using var db = _database.CreateContext();
        var user = await db.Users.SingleAsync();
        Assert.Equal(Email, user.Email);
        Assert.False(string.IsNullOrEmpty(user.PasswordHash));
        Assert.False(string.Equals(password, user.PasswordHash, StringComparison.Ordinal));

        using var signIn = await SubmitAsync(client, LoginPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        var authCookie = Assert.Single(signIn.Headers.GetValues("Set-Cookie")
            .Select(header => SetCookieHeaderValue.Parse(header)),
            cookie => cookie.Name == $".AspNetCore.{IdentityConstants.ApplicationScheme}");
        Assert.True(authCookie.HttpOnly);
        Assert.True(authCookie.Secure);
        Assert.Equal(SameSiteMode.Lax, authCookie.SameSite);
        Assert.Null(authCookie.Expires);

        using var otherSession = CreateClient();
        using var secondLogin = await SubmitAsync(otherSession, LoginPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.Redirect, secondLogin.StatusCode);

        using var authenticated = await client.GetAsync(ExpensesPath);
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);

        using var previousSession = CreateClient();
        previousSession.DefaultRequestHeaders.Add("Cookie", $"{authCookie.Name}={authCookie.Value}");
        using var beforeLogout = await previousSession.GetAsync(ExpensesPath);
        Assert.Equal(HttpStatusCode.OK, beforeLogout.StatusCode);

        using var signOut = await SubmitAsync(client, LogoutPath, [], formPath: "/");
        Assert.Equal(HttpStatusCode.Redirect, signOut.StatusCode);

        using var signedOut = await client.GetAsync(ExpensesPath);
        AssertRedirectsToLogin(signedOut);

        // The server must reject the same cookie that worked before sign-out.
        using var previous = await previousSession.GetAsync(ExpensesPath);
        AssertRedirectsToLogin(previous);
        using var independent = await otherSession.GetAsync(ExpensesPath);
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
    }

    [Fact]
    public async Task Registration_RejectsShortPasswordsAndDuplicateAddresses()
    {
        using var client = CreateClient();
        using var shortPassword = await SubmitAsync(client, RegisterPath, AccountFields(Email, NewPassword()[..14]));
        Assert.Equal(HttpStatusCode.OK, shortPassword.StatusCode);

        await using var db = _database.CreateContext();
        Assert.False(await db.Users.AnyAsync());

        var password = NewPassword();
        using var original = await SubmitAsync(client, RegisterPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.Redirect, original.StatusCode);
        using var created = await client.GetAsync(RegisterPath);
        const string message = "Jeśli konto jest gotowe, możesz się zalogować.";
        Assert.Contains(message, await ReadHtmlAsync(created));
        using var duplicate = await SubmitAsync(client, RegisterPath, AccountFields(Email.ToUpperInvariant(), NewPassword()));
        Assert.Equal(HttpStatusCode.Redirect, duplicate.StatusCode);
        Assert.Equal(original.Headers.Location, duplicate.Headers.Location);
        using var repeated = await client.GetAsync(RegisterPath);
        Assert.Contains(message, await ReadHtmlAsync(repeated));
        Assert.Equal(Email, (await db.Users.SingleAsync()).Email);
        using var login = await SubmitAsync(client, LoginPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    [Fact]
    public async Task ExpiredSession_RequiresSignInAgain()
    {
        using var client = CreateClient();
        await RegisterAndSignInAsync(client);
        using var signedIn = await client.GetAsync(ExpensesPath);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);

        var options = _app!.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        Assert.Equal(TimeSpan.FromMinutes(30), options.ExpireTimeSpan);
        Assert.False(options.SlidingExpiration);
        _clock.UtcNow += options.ExpireTimeSpan + TimeSpan.FromSeconds(1);

        using var expired = await client.GetAsync(ExpensesPath);
        AssertRedirectsToLogin(expired);
    }

    [Fact]
    public async Task ProtectedFinancePages_RequireSignIn()
    {
        using var client = CreateClient();
        var expenseId = Guid.NewGuid();
        var paths = new[]
        {
            ExpensesPath, CreateExpensePath, $"/Expenses/Edit/{expenseId}", $"/Expenses/Delete/{expenseId}",
            BankImportPath, BankTransactionsPath, SavingsPath, $"{SavingsPath}/Details/{expenseId}",
            SavingsPlanPath, $"{SavingsPath}/StatementPeriod/{expenseId}"
        };
        foreach (var path in paths)
        {
            using var response = await client.GetAsync(path);
            AssertRedirectsToLogin(response);
        }
    }

    [Fact]
    public async Task Login_ReturnsGenericErrorAndEnforcesLockout()
    {
        using var client = CreateClient();
        var password = NewPassword();
        await RegisterAsync(client, password);

        var identityOptions = _app!.Services.GetRequiredService<IOptions<IdentityOptions>>().Value;
        Assert.Equal(5, identityOptions.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(1), identityOptions.Lockout.DefaultLockoutTimeSpan);
        await using (var db = _database.CreateContext())
        {
            var user = await db.Users.SingleAsync();
            Assert.True(user.LockoutEnabled);
            user.AccessFailedCount = identityOptions.Lockout.MaxFailedAccessAttempts - 1;
            await db.SaveChangesAsync();
        }

        using var unknown = await SubmitAsync(client, LoginPath, AccountFields("nieznany@example.test", password));
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Contains(LoginFailure, await ReadHtmlAsync(unknown));

        using var invalid = await SubmitAsync(client, LoginPath, AccountFields(Email, NewPassword()));
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        Assert.Contains(LoginFailure, await ReadHtmlAsync(invalid));

        using var locked = await SubmitAsync(client, LoginPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.OK, locked.StatusCode);
        Assert.Contains(LoginFailure, await ReadHtmlAsync(locked));

        await using var readDb = _database.CreateContext();
        var lockedUser = await readDb.Users.SingleAsync();
        Assert.True(lockedUser.LockoutEnd > DateTimeOffset.UtcNow);

        using var protectedPage = await client.GetAsync(ExpensesPath);
        AssertRedirectsToLogin(protectedPage);
    }

    [Fact]
    public async Task Login_LimitsPostsAndKeepsTheFormAvailable()
    {
        using var client = CreateClient();
        for (var i = 0; i < 4; i++)
        {
            using var response = await SubmitAsync(client, LoginPath, AccountFields(Email, NewPassword()));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        using var limited = await SubmitAsync(client, LoginPath, AccountFields(Email, NewPassword()));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var form = await client.GetAsync(LoginPath);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
    }

    [Fact]
    public async Task AccountForms_RequireAntiforgeryToken()
    {
        using var client = CreateClient();
        var password = NewPassword();
        await RegisterAsync(client, password);

        using var register = await SubmitAsync(client, RegisterPath, AccountFields("drugie@example.test", password), includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);

        using var login = await SubmitAsync(client, LoginPath, AccountFields(Email, password), includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);

        await using var db = _database.CreateContext();
        Assert.Equal(Email, (await db.Users.SingleAsync()).Email);
        using var protectedPage = await client.GetAsync(ExpensesPath);
        AssertRedirectsToLogin(protectedPage);
    }

    [Fact]
    public async Task AuthenticatedForms_RequireAntiforgeryToken()
    {
        using var client = CreateClient();
        await RegisterAndSignInAsync(client);
        await CreateExpenseAsync(client, "Wydatek testowy", "10,00", "2026-11-12", ExpenseCategory.Food);

        await using var db = _database.CreateContext();
        var expense = await db.Expenses.AsNoTracking().SingleAsync();
        var fields = ExpenseFields("Zmiana", "20,00", "2026-11-12", ExpenseCategory.Food);

        using var create = await SubmitAsync(client, CreateExpensePath, fields, includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);

        using var edit = await SubmitAsync(client, $"/Expenses/Edit/{expense.Id}", fields, includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, edit.StatusCode);

        using var delete = await SubmitAsync(client, $"/Expenses/Delete/{expense.Id}", [], includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);

        using var logout = await SubmitAsync(client, LogoutPath, [], includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);

        var saved = await db.Expenses.AsNoTracking().SingleAsync();
        Assert.Equal(expense.Id, saved.Id);
        Assert.Equal("Wydatek testowy", saved.Description);
        Assert.Equal(10m, saved.Amount);

        using var authenticated = await client.GetAsync(ExpensesPath);
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
    }

    [Fact]
    public async Task Expenses_OwnerCanCreateFilterEditAndDelete()
    {
        using var client = CreateClient();
        await RegisterAndSignInAsync(client);
        var missingDate = ExpenseFields("Brak daty", "12,50", "", ExpenseCategory.Food);
        using var invalidCreate = await SubmitAsync(client, CreateExpensePath, missingDate);
        Assert.Equal(HttpStatusCode.OK, invalidCreate.StatusCode);

        await using var db = _database.CreateContext();
        Assert.False(await db.Expenses.AnyAsync());

        const string formattedDescription = "<b>Kawa & herbata</b>";
        await CreateExpenseAsync(client, formattedDescription, "12,50", "2026-11-01", ExpenseCategory.Food);
        await CreateExpenseAsync(client, "Koniec miesiąca", "2,00", "2026-11-30", ExpenseCategory.Food);
        await CreateExpenseAsync(client, "Inna kategoria", "20,00", "2026-11-30", ExpenseCategory.Transport);
        await CreateExpenseAsync(client, "Inny miesiąc", "7,00", "2026-12-01", ExpenseCategory.Food);

        using var filtered = await client.GetAsync($"{ExpensesPath}?From=2026-11-01&To=2026-11-30&Category={ExpenseCategory.Food}");
        Assert.Equal(HttpStatusCode.OK, filtered.StatusCode);
        var rawHtml = await filtered.Content.ReadAsStringAsync();
        Assert.Contains(WebUtility.HtmlEncode(formattedDescription), rawHtml);
        Assert.DoesNotContain(formattedDescription, rawHtml);
        var html = WebUtility.HtmlDecode(rawHtml);
        Assert.Contains("Koniec miesiąca", html);
        Assert.Contains("14,50 zł", html);
        Assert.DoesNotContain("Inna kategoria", html);
        Assert.DoesNotContain("Inny miesiąc", html);

        using var reversed = await client.GetAsync($"{ExpensesPath}?From=2026-11-30&To=2026-11-01");
        Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
        Assert.Contains("Data końcowa musi być równa dacie początkowej lub późniejsza.", await ReadHtmlAsync(reversed));

        var expense = await db.Expenses.AsNoTracking().SingleAsync(item => item.Description == formattedDescription);
        var editPath = $"/Expenses/Edit/{expense.Id}";
        using var invalidEdit = await SubmitAsync(client, editPath, ExpenseFields("Zmieniony opis", "12,345", "2026-11-01", ExpenseCategory.Food));
        Assert.Equal(HttpStatusCode.OK, invalidEdit.StatusCode);
        Assert.Contains("Podaj kwotę z dokładnością do groszy.", await ReadHtmlAsync(invalidEdit));
        Assert.Equal(12.50m, await db.Expenses.Where(item => item.Id == expense.Id).Select(item => item.Amount).SingleAsync());

        using var validEdit = await SubmitAsync(client, editPath, ExpenseFields("Zmieniony opis", "15,25", "2026-11-02", ExpenseCategory.Other));
        Assert.Equal(HttpStatusCode.Redirect, validEdit.StatusCode);
        var edited = await db.Expenses.AsNoTracking().SingleAsync(item => item.Id == expense.Id);
        Assert.Equal(expense.UserId, edited.UserId);
        Assert.Equal(new DateOnly(2026, 11, 2), edited.OccurredOn);
        Assert.Equal("Zmieniony opis", edited.Description);
        Assert.Equal(15.25m, edited.Amount);
        Assert.Equal(ExpenseCategory.Other, edited.Category);

        var deletePath = $"/Expenses/Delete/{expense.Id}";
        using var confirmation = await client.GetAsync(deletePath);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.True(await db.Expenses.AnyAsync(item => item.Id == expense.Id));

        using var deleted = await SubmitAsync(client, deletePath, []);
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.False(await db.Expenses.AnyAsync(item => item.Id == expense.Id));
    }

    [Fact]
    public async Task Import_OnePreviewPerOwnerKeepsOtherAccountsAndNewTabsIndependent()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");
        var first = await PreviewBankImportAsync(owner);
        var independent = await PreviewBankImportAsync(other);
        var latest = await PreviewBankImportAsync(owner, BankCsv.Replace("100,00 PLN", "200,00 PLN"));

        using var stale = await SubmitAsync(owner, BankImportSavePath, new() { ["previewId"] = first }, BankImportPath);
        Assert.Contains("Podgląd jest niedostępny", await ReadHtmlAsync(stale));
        await using var db = _database.CreateContext();
        Assert.False(await db.BankTransactions.AnyAsync());

        using var save = await SubmitAsync(owner, BankImportSavePath, new() { ["previewId"] = latest }, BankImportPath);
        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);
        using var separate = await SubmitAsync(other, BankImportSavePath, new() { ["previewId"] = independent }, BankImportPath);
        Assert.Equal(HttpStatusCode.Redirect, separate.StatusCode);
        Assert.Equal(4, await db.BankTransactions.CountAsync());
        Assert.Equal(1, await db.BankTransactions.CountAsync(row => row.Amount == 200m));
    }

    [Fact]
    public async Task BankImport_ConfirmsOnceAndShowsOnlyOwnerTransactions()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");

        var previewId = await PreviewBankImportAsync(owner);
        await using var db = _database.CreateContext();
        Assert.False(await db.BankTransactions.AnyAsync());

        var fields = new Dictionary<string, string> { ["previewId"] = previewId };
        using var missingToken = await SubmitAsync(owner, BankImportSavePath, fields, includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var foreignSave = await SubmitAsync(other, BankImportSavePath, fields, BankImportPath);
        Assert.Equal(HttpStatusCode.OK, foreignSave.StatusCode);
        Assert.Contains("Podgląd jest niedostępny", await ReadHtmlAsync(foreignSave));
        Assert.False(await db.BankTransactions.AnyAsync());

        using var save = await SubmitAsync(owner, BankImportSavePath, fields, BankImportPath);
        Assert.Equal(HttpStatusCode.Redirect, save.StatusCode);

        var amounts = await db.BankTransactions
            .OrderBy(item => item.Amount)
            .Select(item => item.Amount)
            .ToArrayAsync();
        Assert.Equal(new[] { -12.34m, 100m }, amounts);

        fields["previewId"] = await PreviewBankImportAsync(owner);
        using var duplicate = await SubmitAsync(owner, BankImportSavePath, fields, BankImportPath);
        Assert.Equal(HttpStatusCode.Redirect, duplicate.StatusCode);
        Assert.Equal(2, await db.BankTransactions.CountAsync());

        using var duplicateStatus = await owner.GetAsync(BankImportPath);
        Assert.Equal(HttpStatusCode.OK, duplicateStatus.StatusCode);
        Assert.Contains("Ten wyciąg został już zapisany.", await ReadHtmlAsync(duplicateStatus));

        using var ownerList = await owner.GetAsync(BankTransactionsPath);
        Assert.Equal(HttpStatusCode.OK, ownerList.StatusCode);
        var ownerHtml = await ReadHtmlAsync(ownerList);
        Assert.Contains("Obciążenie testowe", ownerHtml);
        Assert.Contains("Wpływ testowy", ownerHtml);

        using var otherList = await other.GetAsync(BankTransactionsPath);
        Assert.Equal(HttpStatusCode.OK, otherList.StatusCode);
        var otherHtml = await ReadHtmlAsync(otherList);
        Assert.Contains("Brak zapisanych operacji", otherHtml);
        Assert.DoesNotContain("Obciążenie testowe", otherHtml);
        Assert.DoesNotContain("Wpływ testowy", otherHtml);
    }

    [Fact]
    public async Task Import_RejectsOverlappingSavesAndReleasesCapacityForRetries()
    {
        using var owner = CreateClient();
        using var second = CreateClient();
        using var third = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(second, "second@example.test");
        await RegisterAndSignInAsync(third, "third@example.test");
        var firstId = await PreviewBankImportAsync(owner);
        var secondId = await PreviewBankImportAsync(second);
        var thirdId = await PreviewBankImportAsync(third);

        static Task<HttpResponseMessage> SaveAsync(HttpClient client, string id) =>
            SubmitAsync(client, BankImportSavePath, new() { ["previewId"] = id }, BankImportPath);

        // Pause inside EF, after the duplicate check, to keep the race window deterministic.
        _importSaves.Pause();
        var firstSave = SaveAsync(owner, firstId);
        Task<HttpResponseMessage> secondSave;
        try
        {
            await _importSaves.WaitForSaveAsync();
            using var duplicate = await SaveAsync(owner, firstId).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(HttpStatusCode.TooManyRequests, duplicate.StatusCode);

            secondSave = SaveAsync(second, secondId);
            await _importSaves.WaitForSaveAsync();
            using var busy = await SaveAsync(third, thirdId).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(HttpStatusCode.TooManyRequests, busy.StatusCode);
            Assert.Equal(2, _importSaves.Arrivals);
        }
        finally
        {
            _importSaves.Resume();
        }

        using var saved = await firstSave;
        using var alsoSaved = await secondSave;
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, alsoSaved.StatusCode);
        using var retry = await SaveAsync(third, thirdId);
        Assert.Equal(HttpStatusCode.Redirect, retry.StatusCode);
        using var stale = await SaveAsync(owner, firstId);
        Assert.Contains("Podgląd jest niedostępny", await ReadHtmlAsync(stale));

        await using var db = _database.CreateContext();
        var counts = await db.BankTransactions.GroupBy(row => row.UserId)
            .Select(group => group.Count()).ToArrayAsync();
        Assert.Equal(new[] { 2, 2, 2 }, counts);
    }

    [Fact]
    public async Task Import_LimitsPostsPerUser()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");
        for (var i = 0; i < 12; i++)
            await PreviewBankImportAsync(owner);

        using var limited = await SubmitAsync(owner, BankImportSavePath, new(), BankImportPath);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        await ImportTestStatementAsync(other);
    }

    [Fact]
    public async Task BankImport_OwnerCanDeleteAndReimportOnlyTheSelectedStatement()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");
        await ImportTestStatementAsync(owner);

        await using var db = _database.CreateContext();
        var ownerId = await db.Users
            .Where(user => user.Email == Email)
            .Select(user => user.Id)
            .SingleAsync();
        var original = await db.BankTransactions
            .Where(item => item.UserId == ownerId && item.ImportRowNumber == 1)
            .Select(item => new { item.Id, item.ImportFileHash })
            .SingleAsync();

        await ImportTestStatementAsync(other);
        await ImportTestStatementAsync(owner, BankCsvHeader + "\n" +
            "2026-11-08;Inny wyciąg;Konto testowe;Transport;-10,00 PLN");

        var selectedRows = db.BankTransactions
            .Where(item => item.UserId == ownerId && item.ImportFileHash == original.ImportFileHash);
        var unrelatedRows = db.BankTransactions
            .Where(item => item.UserId != ownerId || item.ImportFileHash != original.ImportFileHash)
            .OrderBy(item => item.Id)
            .Select(item => item.Id);
        var unrelatedIds = await unrelatedRows.ToArrayAsync();
        Assert.Equal(2, await selectedRows.CountAsync());
        Assert.Equal(3, unrelatedIds.Length);

        var path = $"/Expenses/DeleteBankImport/{original.Id}";
        using var foreignConfirmation = await other.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, foreignConfirmation.StatusCode);
        using var foreignDelete = await SubmitAsync(other, path, [], BankImportPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);
        using var missingToken = await SubmitAsync(owner, path, [], includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var confirmation = await owner.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Contains("<strong>2</strong>", await ReadHtmlAsync(confirmation));
        Assert.Equal(2, await selectedRows.CountAsync());

        using var deleted = await SubmitAsync(owner, path, []);
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.False(await selectedRows.AnyAsync());
        Assert.Equal(unrelatedIds, await unrelatedRows.ToArrayAsync());

        await ImportTestStatementAsync(owner);
        using var staleDelete = await SubmitAsync(owner, path, [], BankImportPath);
        Assert.Equal(HttpStatusCode.NotFound, staleDelete.StatusCode);
        Assert.Equal(2, await selectedRows.CountAsync());
        Assert.Equal(unrelatedIds, await unrelatedRows.ToArrayAsync());
    }

    [Fact]
    public async Task BankTransactions_MonthlyTotalsCoverAllPagesForTheSelectedAccountAndMonth()
    {
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");

        var rows = Enumerable.Range(1, 50)
            .Select(number =>
            {
                var category = number switch
                {
                    48 or 49 => "Transport",
                    50 => "",
                    _ => "Żywność"
                };
                return $"2026-11-30;Obciążenie {number};Konto testowe;{category};-1,00 PLN";
            })
            .Append("2026-11-01;Wpływ z pierwszego dnia;Konto testowe;Żywność;100,00 PLN")
            .Append("2026-10-31;Operacja z października;Konto testowe;Wpływy;700,00 PLN")
            .Append("2026-12-01;Operacja z grudnia;Konto testowe;Wpływy;800,00 PLN");
        await ImportTestStatementAsync(owner, BankCsvHeader + "\n" + string.Join("\n", rows));
        await ImportTestStatementAsync(other);

        using var firstPage = await owner.GetAsync(BankTransactionsPath + "?Month=2026-11");
        Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
        var firstHtml = await ReadHtmlAsync(firstPage);
        Assert.Contains("""id="monthly-credits">100,00 PLN</dd>""", firstHtml);
        Assert.Contains("""id="monthly-debits">50,00 PLN</dd>""", firstHtml);
        Assert.Contains("""id="monthly-net">50,00 PLN</dd>""", firstHtml);
        AssertCategoryShare(firstHtml, "Żywność", "47,00", "0.94");
        AssertCategoryShare(firstHtml, "Transport", "2,00", "0.04");
        AssertCategoryShare(firstHtml, "Bez kategorii", "1,00", "0.02");
        Assert.Contains("Obciążenie 50", firstHtml);
        Assert.DoesNotContain("Wpływ z pierwszego dnia", firstHtml);
        Assert.DoesNotContain("Operacja z października", firstHtml);
        Assert.DoesNotContain("Operacja z grudnia", firstHtml);
        Assert.DoesNotContain("Obciążenie testowe", firstHtml);

        var nextLink = Regex.Match(firstHtml, """href="([^"]+)">\s*Następna\s*</a>""");
        Assert.True(nextLink.Success, "The first page should link to the next page of the selected month.");

        using var nextPage = await owner.GetAsync(nextLink.Groups[1].Value);
        Assert.Equal(HttpStatusCode.OK, nextPage.StatusCode);
        var nextHtml = await ReadHtmlAsync(nextPage);
        Assert.Contains("Wpływ z pierwszego dnia", nextHtml);
        Assert.Contains("""id="monthly-credits">100,00 PLN</dd>""", nextHtml);
        Assert.Contains("""id="monthly-debits">50,00 PLN</dd>""", nextHtml);
        Assert.Contains("""id="monthly-net">50,00 PLN</dd>""", nextHtml);
        AssertCategoryShare(nextHtml, "Żywność", "47,00", "0.94");

        using var emptyMonth = await owner.GetAsync(BankTransactionsPath + "?Month=2026-09");
        Assert.Equal(HttpStatusCode.OK, emptyMonth.StatusCode);
        Assert.DoesNotContain("Obciążenia według kategorii", await ReadHtmlAsync(emptyMonth));
    }

    private static void AssertCategoryShare(string html, string category, string amount, string share)
    {
        var pattern = $"""<dt>{Regex.Escape(category)}</dt>\s*<dd>\s*{Regex.Escape(amount)} PLN\s*<meter\b[^>]*\bvalue="{Regex.Escape(share)}"[^>]*>""";
        Assert.Matches(pattern, html);
    }

    [Fact]
    public async Task SavingsGoals_OwnerCreatesGoalAndRecordsEachContributionOnce()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");

        var fields = new Dictionary<string, string>
        {
            ["RequestId"] = await ReadRequestIdAsync(owner, SavingsPath),
            ["Input.Name"] = "",
            ["Input.TargetAmount"] = "100,001",
            ["Input.TargetDate"] = "2026-11-27"
        };

        using var invalidGoal = await SubmitAsync(owner, SavingsPath, fields);
        Assert.Equal(HttpStatusCode.OK, invalidGoal.StatusCode);
        var invalidGoalHtml = await ReadHtmlAsync(invalidGoal);
        Assert.Contains("Podaj nazwę celu.", invalidGoalHtml);
        Assert.Contains("Podaj dodatnią kwotę z dokładnością do groszy.", invalidGoalHtml);
        Assert.Contains("Wybierz termin od dzisiaj.", invalidGoalHtml);

        await using var db = _database.CreateContext();
        Assert.False(await db.SavingsGoals.AnyAsync());

        const string goalName = "Podróż O'Connor";
        fields["Input.Name"] = $"  {goalName}  ";
        fields["Input.TargetAmount"] = "100,00";
        fields["Input.TargetDate"] = "2027-02-28";
        using var created = await SubmitAsync(owner, SavingsPath, fields);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var detailsPath = Assert.IsType<Uri>(created.Headers.Location).ToString();
        Assert.Contains($"{SavingsPath}/Details/", detailsPath);

        using var repeatedGoal = await SubmitAsync(owner, SavingsPath, fields);
        Assert.Equal(HttpStatusCode.Redirect, repeatedGoal.StatusCode);
        var goal = await db.SavingsGoals.AsNoTracking().SingleAsync();
        Assert.Equal(goalName, goal.Name);
        Assert.Equal(100m, goal.TargetAmount);
        Assert.Equal(new DateOnly(2027, 2, 28), goal.TargetDate);
        Assert.Equal(new DateOnly(2026, 11, 28), goal.CreatedOn);

        using var privateList = await other.GetAsync(SavingsPath);
        Assert.Equal(HttpStatusCode.OK, privateList.StatusCode);
        Assert.DoesNotContain(goalName, await ReadHtmlAsync(privateList));
        using var privateDetails = await other.GetAsync(detailsPath);
        Assert.Equal(HttpStatusCode.NotFound, privateDetails.StatusCode);

        var contribution = new Dictionary<string, string>
        {
            ["RequestId"] = await ReadRequestIdAsync(owner, detailsPath),
            ["Input.Amount"] = "25,25",
            ["Input.OccurredOn"] = "2026-11-29"
        };
        using var future = await SubmitAsync(owner, detailsPath, contribution);
        Assert.Equal(HttpStatusCode.OK, future.StatusCode);
        Assert.Contains("Data wpłaty może być najpóźniej dzisiaj.", await ReadHtmlAsync(future));

        contribution["Input.OccurredOn"] = "2026-11-28";
        using var foreignContribution = await SubmitAsync(other, detailsPath, contribution, SavingsPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignContribution.StatusCode);
        using var missingToken = await SubmitAsync(owner, detailsPath, contribution, includeToken: false);
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
        Assert.False(await db.SavingsContributions.AnyAsync());

        using var saved = await SubmitAsync(owner, detailsPath, contribution);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        using var repeated = await SubmitAsync(owner, detailsPath, contribution);
        Assert.Equal(HttpStatusCode.Redirect, repeated.StatusCode);
        var deposit = await db.SavingsContributions.AsNoTracking().SingleAsync();
        Assert.Equal(goal.Id, deposit.GoalId);
        Assert.Equal(25.25m, deposit.Amount);
        Assert.Equal(new DateOnly(2026, 11, 28), deposit.OccurredOn);

        using var progress = await owner.GetAsync(detailsPath);
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);
        var progressHtml = await ReadHtmlAsync(progress);
        Assert.Contains("""id="savings-saved">25,25 PLN</dd>""", progressHtml);
        Assert.Contains("""id="savings-remaining">74,75 PLN</dd>""", progressHtml);
        Assert.Contains("""id="savings-progress">25""", progressHtml);

        contribution["RequestId"] = await ReadRequestIdAsync(owner, detailsPath);
        contribution["Input.Amount"] = "100.00";
        using var overTarget = await SubmitAsync(owner, detailsPath, contribution);
        Assert.Equal(HttpStatusCode.Redirect, overTarget.StatusCode);
        using var completed = await owner.GetAsync(detailsPath);
        var completedHtml = await ReadHtmlAsync(completed);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        Assert.Contains("""id="savings-saved">125,25 PLN</dd>""", completedHtml);
        Assert.Contains("""id="savings-remaining">0,00 PLN</dd>""", completedHtml);
        Assert.Contains("""id="savings-progress">100""", completedHtml);
        Assert.Contains("Cel osiągnięty.", completedHtml);
        Assert.Equal(2, await db.SavingsContributions.CountAsync());
    }

    [Fact]
    public async Task SavingsPlan_CombinesCoveredMonthsAndOffersAnOptionalSpendingChange()
    {
        _clock.UtcNow = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        using var owner = CreateClient();
        using var other = CreateClient();
        await RegisterAndSignInAsync(owner);
        await RegisterAndSignInAsync(other, "drugie-konto@example.test");

        const string statement = BankCsvHeader + "\n" + """
            2026-11-04;Pensja;Konto testowe;Wpływy;4200,00 PLN
            2026-11-12;Premia;Konto testowe;Wpływy;300,00 PLN
            2026-11-16;Rachunki;Konto testowe;Mieszkanie;-3300,00 PLN
            2026-11-17;Zakupy;Konto testowe;Jedzenie;-400,00 PLN
            2026-11-18;Przelew przychodzący;Konto testowe;Przelewy;700,00 PLN
            2026-11-20;Przelew wychodzący;Konto testowe;Przelewy;-200,00 PLN
            """;
        await ImportTestStatementAsync(owner, statement);
        await ImportTestStatementAsync(owner, BankCsvHeader + "\n" +
            "2026-11-25;Inny plik z tego miesiąca;Konto testowe;Wpływy;9000,00 PLN");
        await ImportTestStatementAsync(other, statement);

        await using var db = _database.CreateContext();
        var ownerId = await db.Users.Where(user => user.Email == Email).Select(user => user.Id).SingleAsync();
        var owningRows = await db.BankTransactions.AsNoTracking()
            .Where(item => item.UserId == ownerId).ToDictionaryAsync(item => item.Description);
        var statementId = owningRows["Pensja"].Id;
        var coveragePath = $"{SavingsPath}/StatementPeriod/{statementId}";
        const string planPath = SavingsPlanPath + "?Months=3";

        using var unconfirmed = await owner.GetAsync(planPath);
        Assert.Equal(HttpStatusCode.OK, unconfirmed.StatusCode);
        var unconfirmedHtml = await ReadHtmlAsync(unconfirmed);
        Assert.Contains("Potwierdź zakres wyciągu", unconfirmedHtml);
        Assert.DoesNotContain("plan-recurring-surplus", unconfirmedHtml);
        using var unauthorizedCoverage = await other.GetAsync(coveragePath);
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedCoverage.StatusCode);

        var period = new Dictionary<string, string>
        {
            ["Input.CoveredFrom"] = "2026-11-04",
            ["Input.CoveredTo"] = "2026-11-30",
            ["Input.Confirmed"] = "true"
        };
        using var foreignPeriod = await SubmitAsync(other, coveragePath, period, SavingsPlanPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignPeriod.StatusCode);
        using var partialPeriod = await SubmitAsync(owner, coveragePath, period);
        Assert.Equal(HttpStatusCode.Redirect, partialPeriod.StatusCode);
        using var partial = await owner.GetAsync(planPath);
        Assert.Equal(HttpStatusCode.OK, partial.StatusCode);
        Assert.DoesNotContain("plan-recurring-surplus", await ReadHtmlAsync(partial));

        period["Input.CoveredFrom"] = "2026-11-01";
        using var fullPeriod = await SubmitAsync(owner, coveragePath, period);
        Assert.Equal(HttpStatusCode.Redirect, fullPeriod.StatusCode);

        using var limitedHistory = await owner.GetAsync(SavingsPlanPath + "?Months=24");
        Assert.Contains("<strong>1 z 24</strong>", await ReadHtmlAsync(limitedHistory));

        await ImportTestStatementAsync(owner, BankCsvHeader + "\n" + """
            2026-09-10;Wrześniowy wpływ;Konto testowe;Wpływy;1100,00 PLN
            2026-09-20;Wrześniowy posiłek;Konto testowe;Restauracje;-300,00 PLN
            2026-10-10;Październikowy posiłek;Konto testowe;Restauracje;-300,00 PLN
            """);
        await ImportTestStatementAsync(owner, BankCsvHeader + "\n" + """
            2026-10-10;Październikowy posiłek;Konto testowe;Restauracje;-300,00 PLN
            2026-10-20;Październikowy wpływ;Konto testowe;Wpływy;1500,00 PLN
            """);

        var septemberId = await db.BankTransactions.Where(item =>
            item.UserId == ownerId && item.ImportRowNumber == 1 && item.Description == "Wrześniowy wpływ")
            .Select(item => item.Id).SingleAsync();
        var octoberId = await db.BankTransactions.Where(item =>
            item.UserId == ownerId && item.ImportRowNumber == 1 && item.Description == "Październikowy posiłek")
            .Select(item => item.Id).SingleAsync();
        foreach (var (id, from, to) in new[]
        {
            (septemberId, "2026-09-01", "2026-10-15"),
            (octoberId, "2026-10-10", "2026-10-31")
        })
        {
            period["Input.CoveredFrom"] = from;
            period["Input.CoveredTo"] = to;
            using var approval = await SubmitAsync(owner, $"{SavingsPath}/StatementPeriod/{id}", period);
            Assert.Equal(HttpStatusCode.Redirect, approval.StatusCode);
        }

        const string kindPath = BankTransactionsPath + "?handler=SetPlanningKind";
        var kindFields = new Dictionary<string, string>
        {
            ["id"] = owningRows["Premia"].Id.ToString(),
            ["kind"] = "OneOffIncome"
        };
        using var foreignKind = await SubmitAsync(other, kindPath, kindFields, BankTransactionsPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignKind.StatusCode);
        using var oneOff = await SubmitAsync(owner, kindPath, kindFields, BankTransactionsPath);
        Assert.Equal(HttpStatusCode.Redirect, oneOff.StatusCode);

        kindFields["kind"] = "OwnTransfer";
        foreach (var description in new[] { "Przelew przychodzący", "Przelew wychodzący" })
        {
            kindFields["id"] = owningRows[description].Id.ToString();
            using var transfer = await SubmitAsync(owner, kindPath, kindFields, BankTransactionsPath);
            Assert.Equal(HttpStatusCode.Redirect, transfer.StatusCode);
        }

        var goal = new SavingsGoal
        {
            UserId = ownerId,
            Name = "Kurs zawodowy",
            TargetAmount = 1920m,
            CreatedOn = new DateOnly(2026, 12, 1),
            TargetDate = new DateOnly(2027, 4, 1)
        };
        db.SavingsGoals.Add(goal);
        await db.SaveChangesAsync();

        using var unauthorizedPlan = await other.GetAsync($"{planPath}&GoalId={goal.Id}");
        Assert.Equal(HttpStatusCode.NotFound, unauthorizedPlan.StatusCode);
        using var otherPlan = await other.GetAsync(planPath);
        Assert.DoesNotContain("plan-recurring-surplus", await ReadHtmlAsync(otherPlan));

        var fields = new Dictionary<string, string>
        {
            ["Months"] = "3",
            ["GoalId"] = goal.Id.ToString(),
            ["Reserve"] = "200,00"
        };
        using var result = await SubmitAsync(owner, SavingsPlanPath, fields);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await ReadHtmlAsync(result);
        Assert.Contains("<strong>3 z 3</strong>", html);
        Assert.Contains("""id="plan-one-off">100,00 zł</dd>""", html);
        Assert.Contains("""id="plan-recurring-surplus">833,33 zł</dd>""", html);
        Assert.Contains("""id="plan-base-amount">633,33 zł</dd>""", html);
        Assert.Contains("""id="plan-base-date">01.04.2027 · 4 mies.</dd>""", html);
        Assert.Contains("""name="suggestion" value="Restauracje" """, html);
        Assert.DoesNotContain("plan-adjusted-amount", html);

        const string trySuggestion = SavingsPlanPath + "?handler=Try";
        fields["suggestion"] = "Restauracje";
        using var adjusted = await SubmitAsync(owner, trySuggestion, fields, SavingsPlanPath);
        var adjustedHtml = await ReadHtmlAsync(adjusted);
        Assert.Contains("""id="plan-adjusted-amount">653,33 zł</dd>""", adjustedHtml);
        Assert.Contains("""id="plan-adjusted-date">01.03.2027 · 3 mies.</dd>""", adjustedHtml);
        Assert.Contains("Zobacz postęp w kolejnych miesiącach", adjustedHtml);
        Assert.False(await db.SavingsContributions.AnyAsync());

        fields["suggestion"] = "Mieszkanie";
        using var invalidReduction = await SubmitAsync(owner, trySuggestion, fields, SavingsPlanPath);
        var invalidHtml = await ReadHtmlAsync(invalidReduction);
        Assert.Contains("Wybierz jedną z aktualnych opcji.", invalidHtml);
        Assert.Contains("""id="plan-base-amount">633,33 zł</dd>""", invalidHtml);
        Assert.DoesNotContain("plan-adjusted-amount", invalidHtml);

        fields["Reserve"] = "1200,00";
        using var zeroContribution = await SubmitAsync(owner, SavingsPlanPath, fields);
        var zeroHtml = await ReadHtmlAsync(zeroContribution);
        Assert.Contains("Potrzebna dodatnia miesięczna wpłata", zeroHtml);
        Assert.DoesNotContain("Zobacz postęp w kolejnych miesiącach", zeroHtml);

        var deletePath = $"/Expenses/DeleteBankImport/{statementId}";
        using var delete = await SubmitAsync(owner, deletePath, []);
        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        Assert.False(await db.BankStatementPeriods.AnyAsync(item => item.StatementId == statementId));
    }

    private static async Task<string> ReadRequestIdAsync(HttpClient client, string path)
    {
        using var form = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        var html = await form.Content.ReadAsStringAsync();
        var match = Regex.Match(html, """<input\b[^>]*\bname="RequestId"[^>]*\bvalue="([^"]+)"[^>]*>""");
        Assert.True(Guid.TryParse(match.Groups[1].Value, out _),
            "The form should contain a request ID.");
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task ApplicationLogs_OmitAccountAndExpenseFormValues()
    {
        using var client = CreateClient();
        var password = NewPassword();
        var wrongPassword = NewPassword();
        const string description = "Znacznik prywatności wydatku";

        await RegisterAsync(client, password);
        using var invalid = await SubmitAsync(client, LoginPath, AccountFields(Email, wrongPassword));
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        using var valid = await SubmitAsync(client, LoginPath, AccountFields(Email, password));
        Assert.Equal(HttpStatusCode.Redirect, valid.StatusCode);
        await CreateExpenseAsync(client, description, "10,00", "2026-11-12", ExpenseCategory.Food);

        Assert.True(_logs.Categories.Any(category => category == "Microsoft.EntityFrameworkCore.Database.Command"),
            "The log check should capture database command messages.");
        Assert.False(_logs.Contains(Email), "The email address appeared in the application logs.");
        Assert.False(_logs.Contains(password), "The account password appeared in the application logs.");
        Assert.False(_logs.Contains(wrongPassword), "The rejected password appeared in the application logs.");
        Assert.False(_logs.Contains(description), "The expense description appeared in the application logs.");
    }

    private HttpClient CreateClient() =>
        new(new CookieHandler { InnerHandler = _app!.GetTestServer().CreateHandler() })
        {
            BaseAddress = new Uri("https://localhost")
        };

    private static void AssertRedirectsToLogin(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var target = new Uri(response.RequestMessage!.RequestUri!, response.Headers.Location!);
        Assert.Equal(LoginPath, target.AbsolutePath);
    }

    private static string NewPassword() => RandomNumberGenerator.GetHexString(32);

    private static Dictionary<string, string> AccountFields(string email, string password) => new()
    {
        ["Input.Email"] = email,
        ["Input.Password"] = password
    };

    private static Dictionary<string, string> ExpenseFields(string description, string amount, string date, ExpenseCategory category) => new()
    {
        ["Input.Description"] = description,
        ["Input.Amount"] = amount,
        ["Input.OccurredOn"] = date,
        ["Input.Category"] = category.ToString()
    };

    private static async Task RegisterAsync(HttpClient client, string password, string email = Email)
    {
        using var response = await SubmitAsync(client, RegisterPath, AccountFields(email, password));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task RegisterAndSignInAsync(HttpClient client, string email = Email)
    {
        var password = NewPassword();
        await RegisterAsync(client, password, email);
        using var response = await SubmitAsync(client, LoginPath, AccountFields(email, password));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task CreateExpenseAsync(HttpClient client, string description, string amount, string date, ExpenseCategory category)
    {
        using var response = await SubmitAsync(client, CreateExpensePath, ExpenseFields(description, amount, date, category));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task ImportTestStatementAsync(HttpClient client, string csv = BankCsv)
    {
        var previewId = await PreviewBankImportAsync(client, csv);
        var fields = new Dictionary<string, string> { ["previewId"] = previewId };

        using var response = await SubmitAsync(client, BankImportSavePath, fields, BankImportPath);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<string> PreviewBankImportAsync(HttpClient client, string csv = BankCsv)
    {
        using var form = await client.GetAsync(BankImportPath);
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        var token = ReadAntiforgeryToken(await form.Content.ReadAsStringAsync());

        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(token), AntiforgeryField);
        body.Add(new StringContent(csv, Encoding.UTF8, "text/csv"), "CsvFile", "test.csv");

        using var response = await client.PostAsync(BankImportPath, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"previewId\"\\s+value=\"([^\"]+)\"");
        Assert.True(Guid.TryParse(match.Groups[1].Value, out _),
            "The import preview should contain an ID for confirmation.");

        return match.Groups[1].Value;
    }

    private static string ReadAntiforgeryToken(string html)
    {
        var match = Regex.Match(html,
            """<input\b[^>]*\bname="__RequestVerificationToken"[^>]*\bvalue="([^"]+)"[^>]*>""");
        Assert.True(match.Success, "The test form should contain an antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient client, string path, Dictionary<string, string> fields, string? formPath = null, bool includeToken = true)
    {
        if (includeToken)
        {
            using var form = await client.GetAsync(formPath ?? path);
            Assert.Equal(HttpStatusCode.OK, form.StatusCode);
            var html = await form.Content.ReadAsStringAsync();
            fields = new Dictionary<string, string>(fields)
            {
                [AntiforgeryField] = ReadAntiforgeryToken(html)
            };
        }

        using var body = new FormUrlEncodedContent(fields);
        return await client.PostAsync(path, body);
    }

    private static async Task<string> ReadHtmlAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    private sealed class ImportSaveBarrier : SaveChangesInterceptor
    {
        private readonly SemaphoreSlim _arrived = new(0);
        private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        private volatile bool _paused;

        public int Arrivals => Volatile.Read(ref _arrivals);
        public void Pause() => _paused = true;
        public void Resume() => _resume.TrySetResult();

        public async Task WaitForSaveAsync() =>
            Assert.True(await _arrived.WaitAsync(TimeSpan.FromSeconds(10)), "Import did not reach SaveChanges.");

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (_paused && !_resume.Task.IsCompleted &&
                eventData.Context!.ChangeTracker.Entries<BankTransaction>().Any(e => e.State == EntityState.Added))
            {
                Interlocked.Increment(ref _arrivals);
                _arrived.Release();
                await _resume.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private sealed class CookieHandler : DelegatingHandler
    {
        private readonly CookieContainer _cookies = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var cookieHeader = _cookies.GetCookieHeader(uri);
            if (cookieHeader.Length > 0)
            {
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
            }

            var response = await base.SendAsync(request, cancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
            {
                foreach (var cookie in cookies)
                {
                    _cookies.SetCookies(uri, cookie);
                }
            }

            return response;
        }
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<(string Category, string Message)> _entries = new();

        public IEnumerable<string> Categories => _entries.Select(entry => entry.Category);

        public bool Contains(string value) =>
            _entries.Any(entry => entry.Message.Contains(value, StringComparison.OrdinalIgnoreCase));

        public ILogger CreateLogger(string categoryName) => new CapturedLogger(categoryName, _entries);

        public void Dispose()
        {
        }

        private sealed class CapturedLogger(
            string category,
            ConcurrentQueue<(string Category, string Message)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                entries.Enqueue((category, exception is null ? message : $"{message}{Environment.NewLine}{exception}"));
            }
        }
    }
}
