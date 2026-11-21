using EasyExpenseTracker.Web.Identity;
using EasyExpenseTracker.Web.Models;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;



namespace EasyExpenseTracker.Web.Data
{
    public sealed class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
    {
        public DbSet<Expense> Expenses => Set<Expense>();
        public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.HasDefaultSchema("eet");

            builder.Entity<Expense>(expense =>
            {
                expense.ToTable("Expenses", table =>
                table.HasCheckConstraint("CHK_Expenses_Amount_Positive" , "\"Amount\" > 0"));

                expense.Property(item => item.Description).HasMaxLength(200);
                expense.Property(item => item.Amount).HasPrecision(12, 2);
                expense.Property(item => item.Category).HasDefaultValue(ExpenseCategory.Uncategorized);


                expense.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<BankTransaction>(transaction =>
            {
                transaction.Property(item => item.Amount).HasPrecision(12, 2);
                transaction.Property(item => item.Currency).HasMaxLength(3);
                transaction.Property(item => item.ImportFileHash).HasMaxLength(64);

                transaction.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Restrict);

                transaction.HasIndex(item => new
                {
                    item.UserId,
                    item.ImportFileHash,
                    item.ImportRowNumber
                }).IsUnique();
            });
        }
    }
}
