using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SavePoint.DAL.Contexts;

#nullable disable

namespace SavePoint.DAL.Migrations
{
    /// <summary>
    /// Data-only migration: games imported before this change stored IGDB's 90x90 thumbnail
    /// ("t_thumb") as a protocol-relative URL. Point them at the full-size cover over https,
    /// matching what IgdbImageUrl.ToCoverUrl now produces for new imports.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261202120000_UpgradeIgdbCoverSize")]
    public partial class UpgradeIgdbCoverSize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE [Games]
SET [CoverUrl] = REPLACE([CoverUrl], '/t_thumb/', '/t_cover_big_2x/')
WHERE [CoverUrl] LIKE '%images.igdb.com/%/t\_thumb/%' ESCAPE '\';

UPDATE [Games]
SET [CoverUrl] = 'https:' + [CoverUrl]
WHERE [CoverUrl] LIKE '//images.igdb.com/%';
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE [Games]
SET [CoverUrl] = REPLACE([CoverUrl], '/t_cover_big_2x/', '/t_thumb/')
WHERE [CoverUrl] LIKE '%images.igdb.com/%/t\_cover\_big\_2x/%' ESCAPE '\';

UPDATE [Games]
SET [CoverUrl] = SUBSTRING([CoverUrl], 7, LEN([CoverUrl]))
WHERE [CoverUrl] LIKE 'https://images.igdb.com/%';
");
        }
    }
}
