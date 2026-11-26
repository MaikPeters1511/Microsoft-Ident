using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261126085801_RememberUsedAuthenticatorCodes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LastAuthenticatorCodeAt",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "LastAuthenticatorCodeHash",
            table: "AspNetUsers");

        migrationBuilder.CreateTable(
            name: "UsedAuthenticatorCodes",
            columns: table => new
            {
                AccountId = table.Column<string>(type: "text", nullable: false),
                Hash = table.Column<string>(type: "text", nullable: false),
                UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UsedAuthenticatorCodes", x => new { x.AccountId, x.Hash });
            });

        migrationBuilder.CreateIndex(
            name: "IX_UsedAuthenticatorCodes_UsedAt",
            table: "UsedAuthenticatorCodes",
            column: "UsedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UsedAuthenticatorCodes");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LastAuthenticatorCodeAt",
            table: "AspNetUsers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LastAuthenticatorCodeHash",
            table: "AspNetUsers",
            type: "text",
            nullable: true);
    }
}
