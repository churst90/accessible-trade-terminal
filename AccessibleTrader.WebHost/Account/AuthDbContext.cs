using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// Identity store for hosted accounts, kept in its own SQLite file (auth.db) so it
    /// migrates and backs up independently of the shared OHLCV cache DB (AppDbContext).
    /// Only registered when accounts are enabled.
    /// </summary>
    public class AuthDbContext : IdentityDbContext<AppUser>
    {
        public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options) { }

        /// <summary>Shared charts (docs/SHARED_CHARTS_DESIGN.md), kept so a link outlives a restart.</summary>
        public DbSet<SharedChartRow> SharedCharts => Set<SharedChartRow>();
        /// <summary>Each shared chart's update log, the newest lines only.</summary>
        public DbSet<SharedChartChangeRow> SharedChartChanges => Set<SharedChartChangeRow>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            var user = builder.Entity<AppUser>();
            // Case-insensitive uniqueness for display names. SQLite applies the column's
            // NOCASE collation to comparisons and to the unique index, so "Cody" and "cody"
            // collide. The filter leaves NULL names out of the index: any number of accounts
            // may have no display name.
            user.Property(u => u.DisplayName)
                .HasMaxLength(30)
                .UseCollation("NOCASE");
            user.HasIndex(u => u.DisplayName)
                .IsUnique()
                .HasFilter("\"DisplayName\" IS NOT NULL");

            var share = builder.Entity<SharedChartRow>();
            share.ToTable("SharedCharts");
            share.HasKey(s => s.Id);
            share.Property(s => s.Id).HasMaxLength(32);
            share.Property(s => s.OwnerId).HasMaxLength(64).IsRequired();
            share.Property(s => s.OwnerName).HasMaxLength(30).IsRequired();
            share.Property(s => s.FormJson).IsRequired();
            share.HasIndex(s => s.OwnerId);

            var change = builder.Entity<SharedChartChangeRow>();
            change.ToTable("SharedChartChanges");
            change.HasKey(c => c.Id);
            change.Property(c => c.ShareId).HasMaxLength(32).IsRequired();
            change.Property(c => c.Sentence).HasMaxLength(500).IsRequired();
            change.HasIndex(c => c.ShareId);
        }
    }
}
