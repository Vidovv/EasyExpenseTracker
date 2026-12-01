using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyExpenseTracker.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSavingsPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PlanningKind",
                schema: "eet",
                table: "BankTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "BankStatementPeriods",
                schema: "eet",
                columns: table => new
                {
                    StatementId = table.Column<Guid>(type: "uuid", nullable: false),
                    CoveredFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    CoveredTo = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankStatementPeriods", x => x.StatementId);
                    table.CheckConstraint("CHK_BankStatementPeriods_DateOrder", "\"CoveredTo\" >= \"CoveredFrom\"");
                    table.ForeignKey(
                        name: "FK_BankStatementPeriods_BankTransactions_StatementId",
                        column: x => x.StatementId,
                        principalSchema: "eet",
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CHK_BankTransactions_PlanningKind",
                schema: "eet",
                table: "BankTransactions",
                sql: "\"PlanningKind\" IN (0, 1) OR (\"PlanningKind\" = 2 AND \"Amount\" > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BankStatementPeriods",
                schema: "eet");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_BankTransactions_PlanningKind",
                schema: "eet",
                table: "BankTransactions");

            migrationBuilder.DropColumn(
                name: "PlanningKind",
                schema: "eet",
                table: "BankTransactions");
        }
    }
}
