using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ListPrivacyAndModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ModerationCheckedAt",
                table: "UserLists",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModerationFlag",
                table: "UserLists",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Built-in lists (Want to Play, Finished) are private from now on; owners can make them public again.
            // Quoted identifiers and a plain boolean literal work on both PostgreSQL and SQLite.
            migrationBuilder.Sql("UPDATE \"UserLists\" SET \"IsPublic\" = FALSE WHERE \"IsDefault\" = TRUE;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The visibility change is not undone: which built-in lists were public before isn't recorded,
            // and making private lists public again would be the wrong direction to fail in.
            migrationBuilder.DropColumn(
                name: "ModerationCheckedAt",
                table: "UserLists");

            migrationBuilder.DropColumn(
                name: "ModerationFlag",
                table: "UserLists");
        }
    }
}
