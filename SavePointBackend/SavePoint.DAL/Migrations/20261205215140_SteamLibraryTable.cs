using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <inheritdoc />
    public partial class SteamLibraryTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SteamLibraryGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    SteamAppId = table.Column<int>(type: "integer", nullable: false),
                    PlaytimeMinutes = table.Column<int>(type: "integer", nullable: false),
                    LastPlayedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SteamLibraryGames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SteamLibraryGames_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SteamLibraryGames_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SteamLibraryGames_GameId",
                table: "SteamLibraryGames",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_SteamLibraryGames_UserId_GameId",
                table: "SteamLibraryGames",
                columns: new[] { "UserId", "GameId" },
                unique: true);

            // The Steam library used to be a hidden built-in list ("SteamLibrary"). Move its games over
            // (playtime fills in on the next import), then remove those lists.
            migrationBuilder.Sql("""
                INSERT INTO "SteamLibraryGames" ("Id", "UserId", "GameId", "SteamAppId", "PlaytimeMinutes", "LastPlayedAt", "CreatedAt", "UpdatedAt")
                SELECT DISTINCT ON (l."UserId", i."GameId")
                       gen_random_uuid(), l."UserId", i."GameId", g."SteamAppId", 0, NULL, i."CreatedAt", i."CreatedAt"
                FROM "UserListItems" i
                JOIN "UserLists" l ON l."Id" = i."UserListId"
                JOIN "Games" g ON g."Id" = i."GameId"
                WHERE l."DefaultListType" = 'SteamLibrary' AND g."SteamAppId" IS NOT NULL;

                DELETE FROM "UserListVotes" WHERE "UserListId" IN (SELECT "Id" FROM "UserLists" WHERE "DefaultListType" = 'SteamLibrary');
                DELETE FROM "UserListItems" WHERE "UserListId" IN (SELECT "Id" FROM "UserLists" WHERE "DefaultListType" = 'SteamLibrary');
                DELETE FROM "UserLists" WHERE "DefaultListType" = 'SteamLibrary';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SteamLibraryGames");
        }
    }
}
