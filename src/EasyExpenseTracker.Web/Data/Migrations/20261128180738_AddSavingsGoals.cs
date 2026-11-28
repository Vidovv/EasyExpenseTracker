using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EasyExpenseTracker.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSavingsGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SavingsGoals",
                schema: "eet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TargetAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreatedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    TargetDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavingsGoals", x => x.Id);
                    table.CheckConstraint("CHK_SavingsGoals_TargetAmount_Positive", "\"TargetAmount\" > 0");
                    table.CheckConstraint("CHK_SavingsGoals_TargetDate", "\"TargetDate\" >= \"CreatedOn\"");
                    table.ForeignKey(
                        name: "FK_SavingsGoals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "eet",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SavingsContributions",
                schema: "eet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GoalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavingsContributions", x => x.Id);
                    table.CheckConstraint("CHK_SavingsContributions_Amount_Positive", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_SavingsContributions_SavingsGoals_GoalId",
                        column: x => x.GoalId,
                        principalSchema: "eet",
                        principalTable: "SavingsGoals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SavingsContributions_GoalId_OccurredOn",
                schema: "eet",
                table: "SavingsContributions",
                columns: new[] { "GoalId", "OccurredOn" });

            migrationBuilder.CreateIndex(
                name: "IX_SavingsGoals_UserId_TargetDate",
                schema: "eet",
                table: "SavingsGoals",
                columns: new[] { "UserId", "TargetDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SavingsContributions",
                schema: "eet");

            migrationBuilder.DropTable(
                name: "SavingsGoals",
                schema: "eet");
        }
    }
}
