using System.ComponentModel.DataAnnotations;
using EasyExpenseTracker.Web.Data;
using EasyExpenseTracker.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EasyExpenseTracker.Web.Pages.Savings;

[Authorize]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class StatementPeriodModel(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock) : PageModel
{
    [BindProperty]
    public PeriodInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public Guid? GoalId { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Month { get; set; }

    public BankStatementChoice? Statement { get; private set; }

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (!await LoadStatementAsync(userId, id))
            return NotFound();

        var period = await db.BankStatementPeriods.AsNoTracking()
            .SingleOrDefaultAsync(item => item.StatementId == id && item.Statement.UserId == userId,
                HttpContext.RequestAborted);
        if (period is not null)
        {
            Input.CoveredFrom = period.CoveredFrom;
            Input.CoveredTo = period.CoveredTo;
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id)
    {
        if (!Guid.TryParse(users.GetUserId(User), out var userId))
            return Challenge();

        if (!await LoadStatementAsync(userId, id) || Statement is not { } statement)
            return NotFound();

        if (!Input.Confirmed)
            ModelState.AddModelError("Input.Confirmed", "Potwierdź zakres całego wyciągu.");

        if (Input.CoveredFrom is not DateOnly from || Input.CoveredTo is not DateOnly to)
            return Page();

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        if (from > to || from > statement.FirstOperation || to < statement.LastOperation || to > today)
        {
            ModelState.AddModelError("Input.CoveredTo",
                "Podaj zakres obejmujący wszystkie operacje tego wyciągu i kończący się najpóźniej dzisiaj.");
        }

        if (!ModelState.IsValid)
            return Page();

        try
        {
            var affected = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO eet."BankStatementPeriods" ("StatementId", "CoveredFrom", "CoveredTo")
                SELECT "Id", {from}, {to}
                FROM eet."BankTransactions"
                WHERE "Id" = {id} AND "UserId" = {userId} AND "ImportRowNumber" = 1
                ON CONFLICT ("StatementId") DO UPDATE
                SET "CoveredFrom" = EXCLUDED."CoveredFrom", "CoveredTo" = EXCLUDED."CoveredTo"
                """, HttpContext.RequestAborted);

            return affected > 0
                ? RedirectToPage("./Plan", new { StatementId = id, Month, GoalId })
                : NotFound();
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.ForeignKeyViolation &&
            error.ConstraintName == "FK_BankStatementPeriods_BankTransactions_StatementId")
        {
            return NotFound();
        }
    }

    private async Task<bool> LoadStatementAsync(Guid userId, Guid id)
    {
        Statement = await BankStatements.ForUser(db, userId, id).SingleOrDefaultAsync(HttpContext.RequestAborted);
        return Statement is not null;
    }

    public sealed class PeriodInput
    {
        [Required(ErrorMessage = "Podaj datę początku wyciągu.")]
        public DateOnly? CoveredFrom { get; set; }

        [Required(ErrorMessage = "Podaj datę końca wyciągu.")]
        public DateOnly? CoveredTo { get; set; }

        public bool Confirmed { get; set; }
    }
}
