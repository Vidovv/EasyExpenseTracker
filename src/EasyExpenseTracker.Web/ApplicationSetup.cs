using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace EasyExpenseTracker.Web;

internal static class ApplicationSetup
{
    internal const string CsvPolicy = "csv";
    private const int MaxConcurrentImports = 2;

    internal static void AddServices(IServiceCollection services, NpgsqlDataSource? database)
    {
        if (database is not null)
        {
            services.AddDbContext<ApplicationDbContext>(options =>
                ConfigureDatabase(options, database));

            services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(1);
                options.Password.RequiredLength = 15;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
                .AddEntityFrameworkStores<ApplicationDbContext>();

            services.AddSingleton<ITicketStore, LocalTicketStore>();
            services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
                .Configure<ITicketStore>((options, store) => options.SessionStore = store);

            services.ConfigureApplicationCookie(options =>
            {
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.LoginPath = "/Account/Login";
                options.ExpireTimeSpan = LocalTicketStore.Lifetime;
                options.SlidingExpiration = false;
            });
        }

        services.AddKeyedSingleton<IMemoryCache>("bank-import", (_, _) =>
        new MemoryCache(new MemoryCacheOptions { SizeLimit = 16 }));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Hold both permits through the response, including the duplicate check and SaveChanges.
            // Acquire the account permit first so retries cannot occupy other accounts' slots.
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                ImportConcurrency(perAccount: true),
                ImportConcurrency(perAccount: false));
            options.AddPolicy(CsvPolicy, context => PostLimit(context, CsvPolicy, 12,
                context.User.FindFirstValue(ClaimTypes.NameIdentifier)));
            options.OnRejected = async (rejection, cancellation) =>
            {
                var response = rejection.HttpContext.Response;
                response.ContentType = "text/plain; charset=utf-8";
                response.Headers.RetryAfter = "60";
                await response.WriteAsync("Za dużo prób. Spróbuj ponownie za minutę.", cancellation);
            };
        });

        services.Configure<RateLimiterOptions>(options =>
        {
            options.AddPolicy("login", context => PostLimit(context, "login", 4));
            options.AddPolicy("registration", context => PostLimit(context, "registration", 5));
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddRazorPages();
    }

    private static PartitionedRateLimiter<HttpContext> ImportConcurrency(bool perAccount) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context =>
        {
            if (!HttpMethods.IsPost(context.Request.Method) ||
                context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName != CsvPolicy ||
                context.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } account)
                return RateLimitPartition.GetNoLimiter("skip");

            return RateLimitPartition.GetConcurrencyLimiter(perAccount ? account : "all",
                _ => new ConcurrencyLimiterOptions
                {
                    PermitLimit = perAccount ? 1 : MaxConcurrentImports,
                    QueueLimit = 0
                });
        });

    private static RateLimitPartition<string> PostLimit(HttpContext context, string policy, int limit,
        string? userId = null)
    {
        if (!HttpMethods.IsPost(context.Request.Method))
            return RateLimitPartition.GetNoLimiter("read");

        var key = userId ?? context.Connection.RemoteIpAddress?.ToString() ?? "local";
        return RateLimitPartition.GetSlidingWindowLimiter($"{policy}:{key}", _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = limit,
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
            QueueLimit = 0
        });
    }

    internal static void ConfigureDatabase(DbContextOptionsBuilder options, NpgsqlDataSource database) =>
        options.UseNpgsql(database, postgres =>
            postgres.MigrationsHistoryTable("__EFMigrationsHistory", "eet_migrations"));

    internal static void ConfigurePipeline(WebApplication app, bool identityEnabled)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error");
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseRouting();

        if (identityEnabled)
        {
            app.UseAuthentication();
        }

        app.UseRateLimiter();
        app.UseAuthorization();
        app.MapStaticAssets();
        app.MapRazorPages().WithStaticAssets();
    }
}
