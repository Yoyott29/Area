using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Area.Infrastructure.Migrations
{
    /// <summary>
    /// A password login now requires a confirmed e-mail. Accounts created before confirmation existed never
    /// got a link, so they count as confirmed rather than being locked out. No schema change.
    /// </summary>
    [DbContext(typeof(AreaDb))]
    [Migration("20261221120000_ConfirmExistingAccounts")]
    public partial class ConfirmExistingAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE users SET email_confirmed_at = now() WHERE email_confirmed_at IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The confirmation dates cannot be told apart from real ones: nothing to undo.
        }
    }
}
