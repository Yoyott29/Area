using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Area.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RunStatusFailed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "runs_status_check",
                table: "runs");

            migrationBuilder.AddCheckConstraint(
                name: "runs_status_check",
                table: "runs",
                sql: "status IN ('queued', 'running', 'waiting_retry', 'succeeded', 'failed', 'dead_letter')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "runs_status_check",
                table: "runs");

            migrationBuilder.AddCheckConstraint(
                name: "runs_status_check",
                table: "runs",
                sql: "status IN ('queued', 'running', 'waiting_retry', 'succeeded', 'dead_letter')");
        }
    }
}
