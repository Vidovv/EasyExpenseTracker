using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;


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

using var keyCertificate = OperatingSystem.IsWindows()
    ? null
    : X509CertificateLoader.LoadPkcs12FromFile(
        RequiredPath("DataProtection:CertificatePath"),
        File.ReadAllText(RequiredPath("DataProtection:CertificatePasswordFile")),
        X509KeyStorageFlags.EphemeralKeySet);
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("EasyExpenseTracker")
    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi();
}
else
{
    if (keyCertificate is null || !keyCertificate.HasPrivateKey)
    {
        throw new InvalidOperationException(
            "Certyfikat Data Protection wymaga klucza prywatnego.");
    }

    dataProtection.ProtectKeysWithCertificate(keyCertificate);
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

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
