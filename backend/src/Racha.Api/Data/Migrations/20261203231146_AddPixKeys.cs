using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPixKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pix_key",
                table: "users",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pix_type",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pix_updated_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pix_informed_at",
                table: "members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pix_informed_by_member_id",
                table: "members",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pix_key",
                table: "members",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pix_type",
                table: "members",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_members_pix_informed_by_member_id",
                table: "members",
                column: "pix_informed_by_member_id");

            migrationBuilder.AddForeignKey(
                name: "fk_members_members_pix_informed_by_member_id",
                table: "members",
                column: "pix_informed_by_member_id",
                principalTable: "members",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_members_members_pix_informed_by_member_id",
                table: "members");

            migrationBuilder.DropIndex(
                name: "ix_members_pix_informed_by_member_id",
                table: "members");

            migrationBuilder.DropColumn(
                name: "pix_key",
                table: "users");

            migrationBuilder.DropColumn(
                name: "pix_type",
                table: "users");

            migrationBuilder.DropColumn(
                name: "pix_updated_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "pix_informed_at",
                table: "members");

            migrationBuilder.DropColumn(
                name: "pix_informed_by_member_id",
                table: "members");

            migrationBuilder.DropColumn(
                name: "pix_key",
                table: "members");

            migrationBuilder.DropColumn(
                name: "pix_type",
                table: "members");
        }
    }
}
