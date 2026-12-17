using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261217103502_AddAccountDeletion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DeletionDueAt",
            table: "AspNetUsers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "DeletionId",
            table: "AspNetUsers",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DeletionRequestedAt",
            table: "AspNetUsers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "MessageHistory",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AccountId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                Kind = table.Column<int>(type: "integer", nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MessageHistory", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_DeletionDueAt",
            table: "AspNetUsers",
            column: "DeletionDueAt",
            filter: "\"DeletionDueAt\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_MessageHistory_AccountId",
            table: "MessageHistory",
            column: "AccountId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MessageHistory");

        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_DeletionDueAt",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "DeletionDueAt",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "DeletionId",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "DeletionRequestedAt",
            table: "AspNetUsers");
    }
}
