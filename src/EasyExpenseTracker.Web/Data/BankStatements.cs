using EasyExpenseTracker.Web.Models;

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
}
