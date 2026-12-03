using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DailyBudget.Infrastructure.Persistence.Migrations.UserDb
{
    public partial class AddRecurringOccurrences : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Budgets_UserId_CategoryId_Period_StartsOn",
                table: "Budgets");

            migrationBuilder.CreateTable(
                name: "RecurringOccurrences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    ScheduledOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurringOccurrences", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_UserId_CategoryId_Period",
                table: "Budgets",
                columns: new[] { "UserId", "CategoryId", "Period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringOccurrences_UserId_RuleId_ScheduledOn",
                table: "RecurringOccurrences",
                columns: new[] { "UserId", "RuleId", "ScheduledOn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringOccurrences_UserId_Status_ScheduledOn",
                table: "RecurringOccurrences",
                columns: new[] { "UserId", "Status", "ScheduledOn" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecurringOccurrences");

            migrationBuilder.DropIndex(
                name: "IX_Budgets_UserId_CategoryId_Period",
                table: "Budgets");

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_UserId_CategoryId_Period_StartsOn",
                table: "Budgets",
                columns: new[] { "UserId", "CategoryId", "Period", "StartsOn" },
                unique: true);
        }
    }
}
