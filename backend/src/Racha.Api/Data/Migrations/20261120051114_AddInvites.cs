using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_group_events_group_id_at",
                table: "group_events");

            migrationBuilder.AddColumn<byte[]>(
                name: "invite_token_hash",
                table: "groups",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "invite_version",
                table: "groups",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "sequence",
                table: "group_events",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn);

            migrationBuilder.CreateIndex(
                name: "ix_groups_invite_token_hash",
                table: "groups",
                column: "invite_token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_group_events_group_id_sequence",
                table: "group_events",
                columns: new[] { "group_id", "sequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_groups_invite_token_hash",
                table: "groups");

            migrationBuilder.DropIndex(
                name: "ix_group_events_group_id_sequence",
                table: "group_events");

            migrationBuilder.DropColumn(
                name: "invite_token_hash",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "invite_version",
                table: "groups");

            migrationBuilder.DropColumn(
                name: "sequence",
                table: "group_events");

            migrationBuilder.CreateIndex(
                name: "ix_group_events_group_id_at",
                table: "group_events",
                columns: new[] { "group_id", "at" });
        }
    }
}
