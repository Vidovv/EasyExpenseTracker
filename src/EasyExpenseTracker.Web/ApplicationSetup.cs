using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace EasyExpenseTracker.Web;

internal static class ApplicationSetup
{
    internal static void AddServices(IServiceCollection services, NpgsqlDataSource? database)
    {
        if (database is not null)
        {
            services.AddDbContext<ApplicationDbContext>(options =>
                ConfigureDatabase(options, database));

            services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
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

        services.TryAddSingleton(TimeProvider.System);
        services.AddRazorPages();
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

        app.UseAuthorization();
        app.MapStaticAssets();
        app.MapRazorPages().WithStaticAssets();
    }
}
