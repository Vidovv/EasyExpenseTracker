using Npgsql;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace EasyExpenseTracker.Web.Data
{
    [SupportedOSPlatform("windows")]
    internal static class WindowsPostgreSql
    {
        public static NpgsqlDataSource CreateDataSource(string rootCertificatePath)
        {
            var settings = new NpgsqlConnectionStringBuilder
            {
                Host = "127.0.0.1",
                Port = 15432,
                Database = "easy_expense_tracker",
                Username = "eet_app",
                SslMode = SslMode.VerifyFull,
                RootCertificate = rootCertificatePath
            };

            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UsePasswordProvider(
                _ => ReadPassword(),
                (_, _) => ValueTask.FromResult(ReadPassword()));

            return sourceBuilder.Build();
        }

        private static string ReadPassword()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var path = Path.Combine(localAppData, "EasyExpenseTracker", "PostgreSQL", "app-password.dpapi");
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);

            try
            {
                return Encoding.UTF8.GetString(bytes);

            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }
}
    

