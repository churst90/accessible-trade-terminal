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

        /// <summary>Desktop apps signed in to an account: one row a device, holding only a hash of its refresh token.</summary>
        public DbSet<DeviceSessionRow> DeviceSessions => Set<DeviceSessionRow>();
        /// <summary>Notices for the relay not yet delivered (a retry queue).</summary>
        public DbSet<RelayOutboxRow> RelayOutbox => Set<RelayOutboxRow>();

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

            var device = builder.Entity<DeviceSessionRow>();
            device.ToTable("DeviceSessions");
            device.HasKey(d => d.Id);
            device.Property(d => d.Id).HasMaxLength(22);
            device.Property(d => d.UserId).IsRequired();
            device.Property(d => d.DeviceName).HasMaxLength(60).IsRequired();
            device.Property(d => d.Platform).HasMaxLength(30).IsRequired();
            device.Property(d => d.RefreshHash).HasMaxLength(64).IsRequired();
            device.Property(d => d.PreviousRefreshHash).HasMaxLength(64);
            device.Property(d => d.SecurityStamp).IsRequired();
            // A deleted account takes its devices with it.
            device.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
            device.HasIndex(d => d.UserId);

            var outbox = builder.Entity<RelayOutboxRow>();
            outbox.ToTable("RelayOutbox");
            outbox.HasKey(o => o.Id);
            outbox.Property(o => o.Kind).HasMaxLength(32).IsRequired();
            outbox.Property(o => o.Payload).IsRequired();
        }
    }
}
