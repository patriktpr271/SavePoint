using SavePoint.Entities.Admin;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SavePoint.Entities.Users;
using SavePoint.Entities.Games;
using SavePoint.Entities.Lists;
using SavePoint.Entities.Reviews;
using SavePoint.Common.Enums;
using SavePoint.Entities.Popularity;
using SavePoint.Entities.Jobs;

namespace SavePoint.DAL.Contexts
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        static ApplicationDbContext()
        {
            // Store DateTime as PostgreSQL "timestamp without time zone", like SQL Server's datetime2 did,
            // so existing code (UtcNow values, DateTime.MinValue for "no release date") works unchanged.
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        }

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {
        }

        //API Entitites
        public DbSet<Game> Games { get; set; }
        public DbSet<Genre> Genres { get; set; }
        public DbSet<GameGenre> GameGenres { get; set; }
        public DbSet<GamePlatform> GamePlatforms { get; set; }
        public DbSet<GameCompany> GameCompanies { get; set; }
        public DbSet<Platform> Platforms { get; set; }
        public DbSet<Company> Companies { get; set; }
        public DbSet<Popularity> Popularities { get; set; }

		//Internal Entitites
		public DbSet<Review> Reviews { get; set; }
        public DbSet<UserList> UserLists { get; set; }
        public DbSet<UserListItem> UserListItems { get; set; }
        public DbSet<UserListVote> UserListVotes { get; set; }
        public DbSet<ListReport> ListReports { get; set; }

        // Job Management
        public DbSet<ImportJobRun> ImportJobRuns { get; set; }
        public DbSet<ImportStatistics> ImportStatistics { get; set; }

        // Admin area
        public DbSet<AdminAuditEntry> AdminAuditEntries { get; set; }
        public DbSet<SavePoint.Entities.Steam.SteamLibraryGame> SteamLibraryGames { get; set; }
        public DbSet<SavePoint.Entities.Psn.PsnLibraryGame> PsnLibraryGames { get; set; }
        public DbSet<SavePoint.Entities.Psn.PsnLibraryTitle> PsnLibraryTitles { get; set; }
        public DbSet<GamePsnTitle> GamePsnTitles { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ========= Accounts and admin =========
            modelBuilder.Entity<ApplicationUser>(entity =>
            {
                // Lets the clean-up job find old unconfirmed accounts without a table scan.
                entity.HasIndex(u => new { u.EmailConfirmed, u.CreatedAt });
                entity.Property(u => u.SteamId).HasMaxLength(20);
                entity.HasIndex(u => u.SteamId).IsUnique();
                // Not unique: one PlayStation account may be linked by several SavePoint users.
                entity.Property(u => u.PsnAccountId).HasMaxLength(32);
                entity.Property(u => u.PsnOnlineId).HasMaxLength(16);
                entity.HasIndex(u => u.PsnAccountId);
            });

            modelBuilder.Entity<SavePoint.Entities.Steam.SteamLibraryGame>(entity =>
            {
                entity.HasKey(s => s.Id);
                entity.HasIndex(s => new { s.UserId, s.GameId }).IsUnique();
                entity.Property(s => s.UserId).IsRequired();
                entity.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(s => s.Game).WithMany().HasForeignKey(s => s.GameId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<SavePoint.Entities.Psn.PsnLibraryGame>(entity =>
            {
                entity.HasKey(p => p.Id);
                entity.Property(p => p.UserId).IsRequired();
                entity.Property(p => p.Name).IsRequired();
                entity.Property(p => p.NpCommunicationId).HasMaxLength(32);
                entity.Property(p => p.Platform).HasMaxLength(8);
                entity.Property(p => p.NpServiceName).HasMaxLength(8);
                entity.HasIndex(p => new { p.UserId, p.NpCommunicationId })
                    .IsUnique()
                    .HasFilter("\"NpCommunicationId\" IS NOT NULL");
                entity.HasIndex(p => p.GameId);
                entity.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(p => p.Game).WithMany().HasForeignKey(p => p.GameId).OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<SavePoint.Entities.Psn.PsnLibraryTitle>(entity =>
            {
                entity.HasKey(t => t.Id);
                entity.Property(t => t.UserId).IsRequired();
                entity.Property(t => t.TitleId).HasMaxLength(12).IsRequired();
                entity.HasIndex(t => new { t.UserId, t.TitleId }).IsUnique();
                entity.HasOne(t => t.PsnLibraryGame).WithMany(p => p.Titles).HasForeignKey(t => t.PsnLibraryGameId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GamePsnTitle>(entity =>
            {
                entity.HasKey(t => new { t.GameId, t.TitleId });
                entity.Property(t => t.TitleId).HasMaxLength(12);
                entity.HasIndex(t => t.TitleId);
                entity.HasOne(t => t.Game).WithMany(g => g.PsnTitles).HasForeignKey(t => t.GameId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<AdminAuditEntry>(entity =>
            {
                entity.HasKey(a => a.Id);
                entity.Property(a => a.ActorUserId).HasMaxLength(450);
                entity.Property(a => a.ActorUserName).HasMaxLength(256);
                entity.Property(a => a.Action).HasMaxLength(50);
                entity.Property(a => a.TargetUserId).HasMaxLength(450);
                entity.Property(a => a.TargetUserName).HasMaxLength(256);
                entity.Property(a => a.Details).HasMaxLength(1000);
                entity.HasIndex(a => a.CreatedAt);
            });

            // ========= API Entities =========
            modelBuilder.Entity<Game>(entity =>
            {
                entity.HasKey(g => g.Id);
                entity.HasIndex(g => g.ExternalId).IsUnique();
                entity.HasIndex(g => g.SteamAppId);
            });

            modelBuilder.Entity<Genre>(entity =>
            {
                entity.HasKey(g => g.Id);
                entity.HasIndex(g => g.ExternalId).IsUnique();
            });

            modelBuilder.Entity<Platform>(entity =>
            {
                entity.HasKey(p => p.Id);
                entity.HasIndex(p => p.ExternalId).IsUnique();
            });

            modelBuilder.Entity<Company>(entity =>
            {
                entity.HasKey(c => c.Id);
                entity.HasIndex(c => c.ExternalId).IsUnique();
            });

            // ========= Many-to-Many Relationships =========
            modelBuilder.Entity<GameGenre>(entity =>
            {
                entity.HasKey(gg => gg.Id);
                entity.HasIndex(gg => new { gg.GameId, gg.GenreId }).IsUnique();
                
                entity.HasOne(gg => gg.Game)
                    .WithMany(g => g.GameGenres)
                    .HasForeignKey(gg => gg.GameId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(gg => gg.Genre)
                    .WithMany(g => g.GameGenres)
                    .HasForeignKey(gg => gg.GenreId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GamePlatform>(entity =>
            {
                entity.HasKey(gp => gp.Id);
                entity.HasIndex(gp => new { gp.GameId, gp.PlatformId }).IsUnique();
                
                entity.HasOne(gp => gp.Game)
                    .WithMany(g => g.GamePlatforms)
                    .HasForeignKey(gp => gp.GameId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(gp => gp.Platform)
                    .WithMany(p => p.GamePlatforms)
                    .HasForeignKey(gp => gp.PlatformId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<GameCompany>(entity =>
            {
                entity.HasKey(gc => gc.Id);
                entity.HasIndex(gc => new { gc.GameId, gc.CompanyId});
                entity.Property(gc => gc.Role)
                    .HasConversion<string>();
                
                entity.HasOne(gc => gc.Game)
                    .WithMany(g => g.GameCompanies)
                    .HasForeignKey(gc => gc.GameId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(gc => gc.Company)
                    .WithMany(c => c.GameCompanies)
                    .HasForeignKey(gc => gc.CompanyId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ========= Review =========
            modelBuilder.Entity<Review>(entity =>
            {
                entity.HasKey(r => r.Id);
                entity.HasIndex(r => new { r.GameId, r.UserId }).IsUnique();
                
                entity.HasOne(r => r.Game)
                    .WithMany(g => g.Reviews)
                    .HasForeignKey(r => r.GameId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(r => r.User)
                    .WithMany(u => u.Reviews)
                    .HasForeignKey(r => r.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ========= User List =========
            modelBuilder.Entity<UserList>(entity =>
            {
                entity.HasKey(ul => ul.Id);
                
                entity.HasOne(ul => ul.User)
                    .WithMany(u => u.UserLists)
                    .HasForeignKey(ul => ul.UserId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<UserListItem>(entity =>
            {
                entity.HasKey(uli => uli.Id);
                entity.HasIndex(uli => new { uli.UserListId, uli.GameId }).IsUnique();
                
                entity.HasOne(uli => uli.UserList)
                    .WithMany(ul => ul.UserListItems)
                    .HasForeignKey(uli => uli.UserListId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(uli => uli.Game)
                    .WithMany(g => g.UserListItems)
                    .HasForeignKey(uli => uli.GameId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // ========= User List Vote =========
            modelBuilder.Entity<UserListVote>(entity =>
            {
                entity.HasKey(ulv => ulv.Id);
                entity.HasIndex(ulv => new { ulv.UserListId, ulv.UserId }).IsUnique();
                
                entity.HasOne(ulv => ulv.UserList)
                    .WithMany(ul => ul.Votes)
                    .HasForeignKey(ulv => ulv.UserListId)
                    .OnDelete(DeleteBehavior.Cascade);
                
                entity.HasOne(ulv => ulv.User)
                    .WithMany(u => u.UserListVotes)
                    .HasForeignKey(ulv => ulv.UserId)
                    .OnDelete(DeleteBehavior.NoAction); // Prevent cascading delete conflicts
            });

            // ========= List Report =========
            modelBuilder.Entity<ListReport>(entity =>
            {
                entity.HasKey(r => r.Id);
                entity.HasIndex(r => new { r.UserListId, r.ReporterUserId }).IsUnique();
                entity.HasIndex(r => new { r.ResolvedAt, r.UserListId });

                entity.HasOne(r => r.UserList)
                    .WithMany(ul => ul.Reports)
                    .HasForeignKey(r => r.UserListId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Like votes: no cascade from the user, so a user delete must remove their reports first.
                entity.HasOne(r => r.Reporter)
                    .WithMany()
                    .HasForeignKey(r => r.ReporterUserId)
                    .OnDelete(DeleteBehavior.NoAction);
            });

			// ========= Popularity =========
			modelBuilder.Entity<Popularity>(entity =>
			{
				entity.HasKey(p => p.Id);
				entity.HasIndex(p => p.ExternalId);

				// Configure PopularityScore with higher precision (18 total digits, 10 decimal places)
				entity.Property(p => p.PopularityScore)
					.HasColumnType("decimal(18,10)");

				entity.HasOne(p => p.Game)
					.WithMany(g => g.Popularities)
					.HasForeignKey(p => p.GameId)
					.OnDelete(DeleteBehavior.Cascade);
			});

			// ========= Import Job Management =========
			modelBuilder.Entity<ImportJobRun>(entity =>
			{
				entity.HasKey(ijr => ijr.Id);
				entity.HasIndex(ijr => new { ijr.JobType, ijr.StartedAt });
				entity.HasIndex(ijr => ijr.Status);

				entity.Property(ijr => ijr.Status)
					.HasConversion<string>();

				entity.Property(ijr => ijr.JobType)
					.HasMaxLength(50)
					.IsRequired();

				entity.Property(ijr => ijr.ErrorMessage)
					.HasMaxLength(1000);
			});

			modelBuilder.Entity<ImportStatistics>(entity =>
			{
				entity.HasKey(ist => ist.Id);
				entity.HasIndex(ist => ist.DataType).IsUnique();

				entity.Property(ist => ist.DataType)
					.HasMaxLength(50)
					.IsRequired();
			});
		}
	}
}
