using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddViewLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Os rachas de antes do link de consulta também começam com ele ligado (como os novos)
            migrationBuilder.AddColumn<bool>(
                name: "link_enabled",
                table: "groups",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "link_renewed_at",
                table: "groups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "link_token_hash",
                table: "groups",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "link_version",
                table: "groups",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "ix_groups_link_token_hash",
                table: "groups",
                column: "link_token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_groups_link_token_hash",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "link_enabled",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "link_renewed_at",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "link_token_hash",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "link_version",
                table: "groups");
        }
    }
}
