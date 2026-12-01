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
        public DbSet<BankStatementPeriod> BankStatementPeriods => Set<BankStatementPeriod>();
        public DbSet<SavingsGoal> SavingsGoals => Set<SavingsGoal>();
        public DbSet<SavingsContribution> SavingsContributions => Set<SavingsContribution>();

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
                transaction.ToTable("BankTransactions", table =>
                    table.HasCheckConstraint("CHK_BankTransactions_PlanningKind",
                        "\"PlanningKind\" IN (0, 1) OR (\"PlanningKind\" = 2 AND \"Amount\" > 0)"));
                transaction.Property(item => item.PlanningKind).HasDefaultValue(BankOperationKind.Regular);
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

            builder.Entity<BankStatementPeriod>(period =>
            {
                period.ToTable("BankStatementPeriods", table =>
                    table.HasCheckConstraint("CHK_BankStatementPeriods_DateOrder", "\"CoveredTo\" >= \"CoveredFrom\""));
                period.HasKey(item => item.StatementId);
                period.HasOne(item => item.Statement)
                    .WithOne()
                    .HasForeignKey<BankStatementPeriod>(item => item.StatementId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SavingsGoal>(goal =>
            {
                goal.ToTable("SavingsGoals", table =>
                {
                    table.HasCheckConstraint("CHK_SavingsGoals_TargetAmount_Positive", "\"TargetAmount\" > 0");
                    table.HasCheckConstraint("CHK_SavingsGoals_TargetDate", "\"TargetDate\" >= \"CreatedOn\"");
                });
                goal.Property(item => item.Name).HasMaxLength(100);
                goal.Property(item => item.TargetAmount).HasPrecision(12, 2);
                goal.HasOne<ApplicationUser>()
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                goal.HasIndex(item => new { item.UserId, item.TargetDate });
            });

            builder.Entity<SavingsContribution>(contribution =>
            {
                contribution.ToTable("SavingsContributions", table =>
                    table.HasCheckConstraint("CHK_SavingsContributions_Amount_Positive", "\"Amount\" > 0"));
                contribution.Property(item => item.Amount).HasPrecision(12, 2);
                contribution.HasOne(item => item.Goal)
                    .WithMany(goal => goal.Contributions)
                    .HasForeignKey(item => item.GoalId)
                    .OnDelete(DeleteBehavior.Restrict);
                contribution.HasIndex(item => new { item.GoalId, item.OccurredOn });
            });
        }
    }
}
