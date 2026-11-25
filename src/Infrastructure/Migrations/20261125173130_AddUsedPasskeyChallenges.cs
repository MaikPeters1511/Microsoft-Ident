using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261125173130_AddUsedPasskeyChallenges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UsedPasskeyChallenges",
            columns: table => new
            {
                Hash = table.Column<string>(type: "text", nullable: false),
                UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UsedPasskeyChallenges", x => x.Hash);
            });

        migrationBuilder.CreateIndex(
            name: "IX_UsedPasskeyChallenges_UsedAt",
            table: "UsedPasskeyChallenges",
            column: "UsedAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UsedPasskeyChallenges");
    }
}
