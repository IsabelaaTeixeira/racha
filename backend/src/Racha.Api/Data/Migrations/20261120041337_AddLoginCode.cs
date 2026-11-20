using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLoginCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "code_attempts",
                table: "login_links",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<byte[]>(
                name: "code_hash",
                table: "login_links",
                type: "bytea",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "login_code_failures",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_login_code_failures", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_login_code_failures_email_failed_at",
                table: "login_code_failures",
                columns: new[] { "email", "failed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_login_code_failures_failed_at",
                table: "login_code_failures",
                column: "failed_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "login_code_failures");

            migrationBuilder.DropColumn(
                name: "code_attempts",
                table: "login_links");

            migrationBuilder.DropColumn(
                name: "code_hash",
                table: "login_links");
        }
    }
}
