using Microsoft.AspNetCore.DataProtection;

using EasyExpenseTracker.Web;
using EasyExpenseTracker.Web.Data;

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

ApplicationSetup.AddServices(builder.Services, windowsPostgreSql);

var app = builder.Build();
ApplicationSetup.ConfigurePipeline(app, windowsPostgreSql is not null);
app.Run();
