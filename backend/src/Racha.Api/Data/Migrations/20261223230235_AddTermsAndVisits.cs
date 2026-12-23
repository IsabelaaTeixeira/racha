using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTermsAndVisits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "terms_accepted_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "daily_visits",
                columns: table => new
                {
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    page = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    views = table.Column<int>(type: "integer", nullable: false),
                    visitors = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_daily_visits", x => new { x.day, x.page });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_visits");

            migrationBuilder.DropColumn(
                name: "terms_accepted_at",
                table: "users");
        }
    }
}
