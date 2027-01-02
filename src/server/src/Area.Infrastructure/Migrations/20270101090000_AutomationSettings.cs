using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Area.Infrastructure.Migrations
{
    /// <summary>
    /// The settings saved with an automation (retry_max_attempts, notify_on_failure) and the mark that keeps
    /// the failure mail to one per run (failure_notified_at). Existing automations keep the behaviour they had.
    /// </summary>
    [DbContext(typeof(AreaDb))]
    [Migration("20270101090000_AutomationSettings")]
    public partial class AutomationSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "retry_max_attempts",
                table: "areas",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "notify_on_failure",
                table: "areas",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "failure_notified_at",
                table: "runs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "areas_retry_max_attempts_check",
                table: "areas",
                sql: "retry_max_attempts BETWEEN 1 AND 6");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "areas_retry_max_attempts_check",
                table: "areas");

            migrationBuilder.DropColumn(
                name: "retry_max_attempts",
                table: "areas");

            migrationBuilder.DropColumn(
                name: "notify_on_failure",
                table: "areas");

            migrationBuilder.DropColumn(
                name: "failure_notified_at",
                table: "runs");
        }
    }
}
