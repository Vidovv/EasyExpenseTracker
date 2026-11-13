using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EasyExpenseTracker.Web.Data
{
    public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext(string[] args)
        {
            var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
            optionsBuilder.UseNpgsql(posgres => posgres.MigrationsHistoryTable("__EFMigrationsHistory", "eet_migrations"));

            return new ApplicationDbContext(optionsBuilder.Options);
        }
    }
}
