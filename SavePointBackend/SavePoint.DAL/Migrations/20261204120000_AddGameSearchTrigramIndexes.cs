using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SavePoint.DAL.Contexts;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <summary>
    /// Trigram indexes for the game search (lower(name/summary) LIKE '%term%'), so a search doesn't
    /// scan every game. PostgreSQL only; the model doesn't change, so there is no model snapshot change.
    /// Additive and safe for rollback: an older app version simply doesn't use the indexes.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261204120000_AddGameSearchTrigramIndexes")]
    public partial class AddGameSearchTrigramIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // pg_trgm is a "trusted" extension (PostgreSQL 13+): the database owner may create it.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS \"IX_Games_Name_Trgm\" ON \"Games\" USING gin (lower(\"Name\") gin_trgm_ops);");
            migrationBuilder.Sql(
                "CREATE INDEX IF NOT EXISTS \"IX_Games_Summary_Trgm\" ON \"Games\" USING gin (lower(\"Summary\") gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Games_Summary_Trgm\";");
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Games_Name_Trgm\";");
        }
    }
}
