using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <inheritdoc />
    public partial class PsnLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PsnAccountId",
                table: "AspNetUsers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PsnAvatarUrl",
                table: "AspNetUsers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PsnHistoryVisible",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "PsnLastImportAt",
                table: "AspNetUsers",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PsnOnlineId",
                table: "AspNetUsers",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PsnTrophiesVisible",
                table: "AspNetUsers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PsnTrophySummaryJson",
                table: "AspNetUsers",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GamePsnTitles",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "uuid", nullable: false),
                    TitleId = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GamePsnTitles", x => new { x.GameId, x.TitleId });
                    table.ForeignKey(
                        name: "FK_GamePsnTitles_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PsnLibraryGames",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    GameId = table.Column<Guid>(type: "uuid", nullable: true),
                    NpCommunicationId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Name = table.Column<string>(type: "text", nullable: false),
                    IconUrl = table.Column<string>(type: "text", nullable: true),
                    Platform = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    NpServiceName = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    TrophyProgress = table.Column<int>(type: "integer", nullable: true),
                    EarnedPlatinum = table.Column<int>(type: "integer", nullable: true),
                    EarnedGold = table.Column<int>(type: "integer", nullable: true),
                    EarnedSilver = table.Column<int>(type: "integer", nullable: true),
                    EarnedBronze = table.Column<int>(type: "integer", nullable: true),
                    DefinedPlatinum = table.Column<int>(type: "integer", nullable: true),
                    DefinedGold = table.Column<int>(type: "integer", nullable: true),
                    DefinedSilver = table.Column<int>(type: "integer", nullable: true),
                    DefinedBronze = table.Column<int>(type: "integer", nullable: true),
                    TrophiesUpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PsnLibraryGames", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PsnLibraryGames_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PsnLibraryGames_Games_GameId",
                        column: x => x.GameId,
                        principalTable: "Games",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PsnLibraryTitles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PsnLibraryGameId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    TitleId = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    PlaytimeMinutes = table.Column<int>(type: "integer", nullable: true),
                    LastPlayedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp without time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PsnLibraryTitles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PsnLibraryTitles_PsnLibraryGames_PsnLibraryGameId",
                        column: x => x.PsnLibraryGameId,
                        principalTable: "PsnLibraryGames",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_PsnAccountId",
                table: "AspNetUsers",
                column: "PsnAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_GamePsnTitles_TitleId",
                table: "GamePsnTitles",
                column: "TitleId");

            migrationBuilder.CreateIndex(
                name: "IX_PsnLibraryGames_GameId",
                table: "PsnLibraryGames",
                column: "GameId");

            migrationBuilder.CreateIndex(
                name: "IX_PsnLibraryGames_UserId_NpCommunicationId",
                table: "PsnLibraryGames",
                columns: new[] { "UserId", "NpCommunicationId" },
                unique: true,
                filter: "\"NpCommunicationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PsnLibraryTitles_PsnLibraryGameId",
                table: "PsnLibraryTitles",
                column: "PsnLibraryGameId");

            migrationBuilder.CreateIndex(
                name: "IX_PsnLibraryTitles_UserId_TitleId",
                table: "PsnLibraryTitles",
                columns: new[] { "UserId", "TitleId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GamePsnTitles");

            migrationBuilder.DropTable(
                name: "PsnLibraryTitles");

            migrationBuilder.DropTable(
                name: "PsnLibraryGames");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_PsnAccountId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnAccountId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnAvatarUrl",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnHistoryVisible",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnLastImportAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnOnlineId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnTrophiesVisible",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PsnTrophySummaryJson",
                table: "AspNetUsers");
        }
    }
}
