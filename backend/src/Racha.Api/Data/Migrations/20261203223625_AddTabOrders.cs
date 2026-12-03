using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Racha.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTabOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tab_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    created_by_member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_expense_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    undo_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    undo_member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    undo_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    undo_snapshot = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tab_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_tab_orders_expenses_closed_expense_id",
                        column: x => x.closed_expense_id,
                        principalTable: "expenses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tab_orders_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tab_orders_members_created_by_member_id",
                        column: x => x.created_by_member_id,
                        principalTable: "members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "tab_order_consumers",
                columns: table => new
                {
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tab_order_consumers", x => new { x.order_id, x.member_id });
                    table.ForeignKey(
                        name: "fk_tab_order_consumers_members_member_id",
                        column: x => x.member_id,
                        principalTable: "members",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_tab_order_consumers_tab_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "tab_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tab_order_consumers_member_id",
                table: "tab_order_consumers",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_tab_orders_closed_at",
                table: "tab_orders",
                column: "closed_at",
                filter: "closed_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tab_orders_closed_expense_id",
                table: "tab_orders",
                column: "closed_expense_id");

            migrationBuilder.CreateIndex(
                name: "ix_tab_orders_created_by_member_id",
                table: "tab_orders",
                column: "created_by_member_id");

            migrationBuilder.CreateIndex(
                name: "ix_tab_orders_deleted_at",
                table: "tab_orders",
                column: "deleted_at",
                filter: "deleted_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_tab_orders_group_id",
                table: "tab_orders",
                column: "group_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tab_order_consumers");

            migrationBuilder.DropTable(
                name: "tab_orders");
        }
    }
}
