/*
 * Bookmarkarr - Audiobook Management System
 * Copyright (C) 2024-2026 Bookmarkarr Contributors
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Affero General Public License for more details.
 *
 * You should have received a copy of the GNU Affero General Public License
 * along with this program. If not, see <https://www.gnu.org/licenses/>.
 */
using Microsoft.EntityFrameworkCore;
using Bookmarkarr.Infrastructure.Persistence.Configurations;

namespace Bookmarkarr.Infrastructure.Persistence
{
    public class BookmarkarrDbContext : DbContext
    {
        public DbSet<Audiobook> Audiobooks { get; set; } = null!;
        public DbSet<BookEdition> BookEditions { get; set; } = null!;
        public DbSet<EditionFile> EditionFiles { get; set; } = null!;
        public DbSet<CatalogImportBatch> CatalogImportBatches { get; set; } = null!;
        public DbSet<AudiobookSeriesMembership> AudiobookSeriesMemberships { get; set; } = null!;
        public DbSet<AudiobookExternalIdentifier> AudiobookExternalIdentifiers { get; set; } = null!;
        public DbSet<AudiobookFile> AudiobookFiles { get; set; } = null!;
        public DbSet<MoveJob> MoveJobs { get; set; } = null!;
        public DbSet<ApplicationSettings> ApplicationSettings { get; set; } = null!;
        public DbSet<History> History { get; set; } = null!;
        public DbSet<Indexer> Indexers { get; set; } = null!;

        /// <summary>
        /// Requests made to each indexer, so an hourly budget survives a restart. Pruned past the
        /// window; an unlimited indexer never writes here.
        /// </summary>
        public DbSet<AudiobookBayAvailability> AudiobookBayAvailability { get; set; } = null!;
        public DbSet<IndexerQuotaUsage> IndexerQuotaUsages { get; set; } = null!;
        public DbSet<ApiConfiguration> ApiConfigurations { get; set; } = null!;
        public DbSet<DownloadClientConfiguration> DownloadClientConfigurations { get; set; } = null!;
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<Download> Downloads { get; set; } = null!;
        public DbSet<DownloadProcessingJob> DownloadProcessingJobs { get; set; } = null!;
        public DbSet<DownloadHistory> DownloadHistories { get; set; } = null!;
        public DbSet<BlocklistEntry> BlocklistEntries { get; set; } = null!;
        public DbSet<QualityProfile> QualityProfiles { get; set; } = null!;
        public DbSet<RemotePathMapping> RemotePathMappings { get; set; } = null!;
        public DbSet<ProcessExecutionLog> ProcessExecutionLogs { get; set; } = null!;
        public DbSet<RootFolder> RootFolders { get; set; } = null!;
        public DbSet<MonitoredAuthor> MonitoredAuthors { get; set; } = null!;
        public DbSet<MonitoredSeries> MonitoredSeries { get; set; } = null!;
        public DbSet<AuthorCacheEntry> AuthorCacheEntries { get; set; } = null!;
        public DbSet<SeriesCacheEntry> SeriesCacheEntries { get; set; } = null!;
        public DbSet<UserSession> UserSessions { get; set; } = null!;

        public BookmarkarrDbContext(DbContextOptions<BookmarkarrDbContext> options)
            : base(options)
        {
        }

        public override int SaveChanges()
        {
            try
            {
                return base.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                throw TranslatePersistenceException(ex);
            }
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                return await base.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw;
            }
            catch (DbUpdateException ex)
            {
                throw TranslatePersistenceException(ex);
            }
        }

        private static PersistenceException TranslatePersistenceException(DbUpdateException ex)
        {
            var message = ex.InnerException?.Message ?? ex.Message;
            if (message.IndexOf("UNIQUE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new UniqueConstraintViolationException("A unique persistence constraint was violated.", ex);
            }

            return new PersistenceException("A persistence operation failed.", ex);
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            // Only configure SQLite if no provider was configured externally (e.g. tests using InMemory)
            if (!optionsBuilder.IsConfigured)
            {
                // Apply PRAGMA settings when connection is configured
                optionsBuilder.UseSqlite(options =>
                {
                    options.CommandTimeout(60);
                });
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Apply configuration classes from this assembly to keep the DbContext small and focused.
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookmarkarrDbContext).Assembly);

            // Register commonly used indexes here for safety; prefer moving indexes into configuration classes.
            modelBuilder.Entity<Download>().HasIndex(d => d.Status);
            modelBuilder.Entity<Download>().HasIndex(d => d.DownloadClientId);
            modelBuilder.Entity<Download>().HasIndex(d => d.CompletedAt);

            modelBuilder.Entity<DownloadHistory>().HasIndex(dh => dh.DownloadId);
            modelBuilder.Entity<DownloadHistory>().HasIndex(dh => dh.EventDate);
            modelBuilder.Entity<DownloadHistory>().HasIndex(dh => dh.AudiobookId);
            modelBuilder.Entity<DownloadHistory>().HasIndex(dh => new { dh.DownloadId, dh.EventType });

            // Every budget check counts rows for one indexer inside the rolling window, and pruning
            // sweeps by age, so both read this index rather than the table.
            modelBuilder.Entity<IndexerQuotaUsage>().HasIndex(u => new { u.IndexerId, u.OccurredAtUtc });

            modelBuilder.Entity<DownloadProcessingJob>().HasIndex(j => new { j.DownloadId, j.Status });
            modelBuilder.Entity<DownloadProcessingJob>().HasIndex(j => j.Status);

            modelBuilder.Entity<Audiobook>().HasIndex(a => a.Monitored);
            modelBuilder.Entity<Audiobook>().HasIndex(a => a.LastSearchTime);
            modelBuilder.Entity<Audiobook>().HasIndex(a => a.GoodreadsId).IsUnique();
            modelBuilder.Entity<BookEdition>().HasIndex(e => new { e.BookId, e.MediaType }).IsUnique();
            modelBuilder.Entity<BookEdition>().HasIndex(e => new { e.MediaType, e.Monitored, e.Status });
            modelBuilder.Entity<EditionFile>().HasIndex(f => f.Path).IsUnique();
            modelBuilder.Entity<CatalogImportBatch>().HasIndex(b => b.ExpiresAt);
            modelBuilder.Entity<MonitoredAuthor>().HasIndex(a => new { a.AuthorNameNormalized, a.Region, a.Language }).IsUnique();
            modelBuilder.Entity<MonitoredAuthor>().HasIndex(a => a.LastCheckedAt);
            modelBuilder.Entity<MonitoredSeries>().HasIndex(s => new { s.SeriesNameNormalized, s.Region, s.Language }).IsUnique();
            modelBuilder.Entity<MonitoredSeries>().HasIndex(s => s.LastCheckedAt);
            modelBuilder.Entity<AuthorCacheEntry>().HasIndex(a => new { a.AuthorNameNormalized, a.Region }).IsUnique();
            modelBuilder.Entity<AuthorCacheEntry>().HasIndex(a => new { a.AuthorAsin, a.Region });
            modelBuilder.Entity<SeriesCacheEntry>().HasIndex(s => new { s.SeriesNameNormalized, s.Region }).IsUnique();
            modelBuilder.Entity<SeriesCacheEntry>().HasIndex(s => new { s.SeriesAsin, s.Region });

            modelBuilder.Entity<History>().HasIndex(h => h.Timestamp);
            modelBuilder.Entity<History>().HasIndex(h => h.EventType);
            modelBuilder.Entity<History>().HasIndex(h => h.Outcome);
            modelBuilder.Entity<History>().HasIndex(h => h.AudiobookExternalId);
            modelBuilder.Entity<History>().HasIndex(h => new { h.EditionId, h.Timestamp });
            modelBuilder.Entity<History>().HasIndex(h => new { h.MediaType, h.Timestamp });
            modelBuilder.Entity<History>().HasIndex(h => h.DownloadId);
            modelBuilder.Entity<History>().HasIndex(h => h.DownloadClientId);
            modelBuilder.Entity<History>().HasIndex(h => h.CorrelationId);

            modelBuilder.Entity<MoveJob>().HasIndex(m => new { m.AudiobookId, m.Status });

            modelBuilder.Entity<UserSession>(entity =>
            {
                entity.HasKey(s => s.Id);
                entity.Property(s => s.Username).IsRequired().HasMaxLength(256);
                entity.Property(s => s.TokenHash).IsRequired().HasMaxLength(128);
                entity.Property(s => s.CreatedAt).IsRequired();
                entity.Property(s => s.ExpiresAt).IsRequired();
                entity.Property(s => s.LastAccessed).IsRequired();

                entity.HasIndex(s => s.TokenHash).IsUnique();
                entity.HasIndex(s => s.Username);
                entity.HasIndex(s => s.ExpiresAt);
            });

            // RootFolders table configuration
            modelBuilder.ApplyConfiguration(new RootFolderConfiguration());
        }
    }
}
