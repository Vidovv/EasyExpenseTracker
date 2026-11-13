using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;

if (!OperatingSystem.IsWindows())
{
    throw new PlatformNotSupportedException("EasyExpenseTracker wymaga systemu Windows.");
}

var builder = WebApplication.CreateBuilder(args);

string RequiredPath(string name)
{
    var path = builder.Configuration[name];
    if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
    {
        throw new InvalidOperationException($"Ustaw pelna sciezke: {name}");
    }

    return path;
}

var keyRingPath = RequiredPath("DataProtection:KeyRingPath");

if (!Directory.Exists(keyRingPath))
{
    throw new DirectoryNotFoundException("Brak przygotowanego katalogu kluczy Data Protection");
}

builder.Services.AddDataProtection()
    .SetApplicationName("EasyExpenseTracker")
    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath))
    .ProtectKeysWithDpapi();

using var windowsPostgreSql = builder.Environment.IsDevelopment()
    ? WindowsPostgreSql.CreateDataSource(RequiredPath("PostgreSql:RootCertificate"))
    : null;

if(windowsPostgreSql is not null)
{
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseNpgsql(windowsPostgreSql, postgres =>
            postgres.MigrationsHistoryTable("__EFMigrationsHistory", "eet_migrations")));

    builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 15;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
    })
        .AddEntityFrameworkStores<ApplicationDbContext>();


    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.LoginPath = "/Account/Login";
    });
}


// Add services to the container.
builder.Services.AddRazorPages();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

if(windowsPostgreSql is not null)
{
    app.UseAuthentication();
}

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
