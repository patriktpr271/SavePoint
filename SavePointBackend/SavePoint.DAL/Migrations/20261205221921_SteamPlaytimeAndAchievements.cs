using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <inheritdoc />
    public partial class SteamPlaytimeAndAchievements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AchievementsCheckedAt",
                table: "SteamLibraryGames",
                type: "timestamp without time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AchievementsTotal",
                table: "SteamLibraryGames",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AchievementsUnlocked",
                table: "SteamLibraryGames",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Playtime2WeeksMinutes",
                table: "SteamLibraryGames",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AchievementsCheckedAt",
                table: "SteamLibraryGames");

            migrationBuilder.DropColumn(
                name: "AchievementsTotal",
                table: "SteamLibraryGames");

            migrationBuilder.DropColumn(
                name: "AchievementsUnlocked",
                table: "SteamLibraryGames");

            migrationBuilder.DropColumn(
                name: "Playtime2WeeksMinutes",
                table: "SteamLibraryGames");
        }
    }
}
