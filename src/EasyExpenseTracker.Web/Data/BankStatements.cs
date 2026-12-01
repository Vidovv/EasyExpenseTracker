using EasyExpenseTracker.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace EasyExpenseTracker.Web.Data;

public sealed record BankStatementChoice(Guid Id, DateOnly FirstOperation, DateOnly LastOperation, int Count);

internal static class BankStatements
{
    public static IQueryable<BankStatementChoice> ForUser(
        ApplicationDbContext db, Guid userId, Guid? statementId = null)
    {
        var owned = db.BankTransactions.Where(item => item.UserId == userId);
        var anchors = owned.Where(item => item.ImportRowNumber == 1);
        if (statementId is Guid id)
            anchors = anchors.Where(item => item.Id == id);

        var ranges = owned.GroupBy(item => item.ImportFileHash)
            .Select(group => new
            {
                Hash = group.Key,
                First = group.Min(item => item.OccuredOn),
                Last = group.Max(item => item.OccuredOn),
                Count = group.Count()
            });

        return from anchor in anchors
               join range in ranges on anchor.ImportFileHash equals range.Hash
               orderby range.Last descending, anchor.Id
               select new BankStatementChoice(anchor.Id, range.First, range.Last, range.Count);
    }

    public static IQueryable<BankTransaction> ForRow(ApplicationDbContext db, Guid userId, Guid transactionId)
    {
        var owned = db.BankTransactions.Where(item => item.UserId == userId);
        var hashes = owned.Where(item => item.Id == transactionId).Select(item => item.ImportFileHash);
        return owned.Where(item => hashes.Contains(item.ImportFileHash));
    }

    public static IQueryable<BankTransaction> PlnForMonth(IQueryable<BankTransaction> statement, BankCalendarMonth month)
    {
        var firstDay = month.FirstDay;
        var lastDay = month.LastDay;
        return statement.Where(item => item.Currency == "PLN" &&
            item.OccuredOn >= firstDay && item.OccuredOn <= lastDay);
    }

    public static Task<List<MonthGroup>> GroupMonthAsync(IQueryable<BankTransaction> operations, CancellationToken cancellation) =>
        operations.GroupBy(item => new
            {
                item.PlanningKind,
                Category = item.BankCategory.Trim() == "" ? "Bez kategorii" : item.BankCategory.Trim()
            })
            .Select(group => new MonthGroup(
                group.Key.PlanningKind, group.Key.Category,
                group.Sum(item => item.Amount > 0m ? item.Amount : 0m),
                group.Sum(item => item.Amount < 0m ? -item.Amount : 0m)))
            .ToListAsync(cancellation);

    public static async Task<IReadOnlyList<MonthGroup>> GroupHistoryAsync(
        ApplicationDbContext db, Guid userId, SavingsHistory.Window window, CancellationToken cancellation)
    {
        var from = window.From;
        var to = window.To;
        var keys = window.DailySources.Distinct().ToArray();
        var groups = await db.BankTransactions
            .Where(item => item.UserId == userId && item.Currency == "PLN" &&
                item.OccuredOn >= from && item.OccuredOn <= to && keys.Contains(item.ImportFileHash))
            .GroupBy(item => new
            {
                item.ImportFileHash,
                item.OccuredOn,
                item.PlanningKind,
                Category = item.BankCategory.Trim() == "" ? "Bez kategorii" : item.BankCategory.Trim()
            })
            .Select(group => new
            {
                group.Key.ImportFileHash,
                group.Key.OccuredOn,
                group.Key.PlanningKind,
                group.Key.Category,
                Inflows = group.Sum(item => item.Amount > 0m ? item.Amount : 0m),
                Outflows = group.Sum(item => item.Amount < 0m ? -item.Amount : 0m)
            })
            .ToListAsync(cancellation);

        return groups.Where(group => window.Uses(group.OccuredOn, group.ImportFileHash))
            .Select(group => new MonthGroup(group.PlanningKind, group.Category, group.Inflows, group.Outflows))
            .ToArray();
    }

    public static SavingsPlan CreatePlan(
        IReadOnlyList<MonthGroup> groups, decimal reserve = 0m, decimal reduction = 0m, int months = 1) =>
        new(
            groups.Sum(group => group.Inflows - group.Outflows) / months,
            groups.Where(group => group.Kind != BankOperationKind.OwnTransfer)
                .Sum(group => group.Inflows - group.Outflows) / months,
            groups.Where(group => group.Kind == BankOperationKind.OneOffIncome).Sum(group => group.Inflows) / months,
            reserve, reduction);

    public sealed record MonthGroup(BankOperationKind Kind, string Category, decimal Inflows, decimal Outflows);
}
