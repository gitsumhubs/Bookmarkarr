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

using Bookmarkarr.Application.Audiobooks.Matching;
using Bookmarkarr.Application.Search.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Bookmarkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookmarkarr.Infrastructure.HostedServices.Search
{
    public class AutomaticSearchService(
        ILogger<AutomaticSearchService> logger,
        IAutomaticSearchProcessor processor,
        IWorkerCycleRunner cycleRunner) : BackgroundService
    {
        private static readonly TimeSpan SearchInterval = TimeSpan.FromMinutes(1);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            logger.LogInformation("AutomaticSearchService started");

            await cycleRunner.RunPeriodicAsync(
                nameof(AutomaticSearchService),
                initialDelay: SearchInterval,
                intervalProvider: () => SearchInterval,
                runCycle: processor.RunCycleAsync,
                stoppingToken);

            logger.LogInformation("AutomaticSearchService stopped");
        }
    }

    public class AutomaticSearchProcessor(
        ILogger<AutomaticSearchProcessor> logger,
        IServiceScopeFactory scopeFactory) : IAutomaticSearchProcessor
    {
        private DateTime _nextUnmonitorUtc;

        public async Task RunCycleAsync(CancellationToken cancellationToken)
        {
            using var cycleScope = scopeFactory.CreateScope();
            var db = cycleScope.ServiceProvider.GetRequiredService<BookmarkarrDbContext>();
            var configuration = cycleScope.ServiceProvider.GetRequiredService<IConfigurationService>();
            var settings = await configuration.GetApplicationSettingsAsync();
            var now = DateTime.UtcNow;
            if (settings.UnmonitorImportedEditions && now >= _nextUnmonitorUtc)
            {
                await cycleScope.ServiceProvider.GetRequiredService<IAudiobookRepository>()
                    .UnmonitorSatisfiedEditionsAsync(cancellationToken);
                _nextUnmonitorUtc = now.AddHours(6);
            }

            if (settings.PauseAutomaticSearch)
            {
                return;
            }

            var cutoff = now.AddHours(-6);
            var jobs = await db.BookEditions.AsNoTracking()
                .Where(edition => edition.RequestedSearchUtc != null
                    ? edition.RequestedSearchUtc <= now
                    : edition.Monitored && edition.QualityProfileId != null
                        && (edition.LastSearchTime == null || edition.LastSearchTime < cutoff)
                        && (edition.NextSearchTime == null || edition.NextSearchTime <= now))
                .OrderByDescending(edition => edition.RequestedSearchUtc != null)
                .ThenBy(edition => edition.RequestedSearchUtc)
                .ThenBy(edition => edition.LastSearchTime)
                .ThenBy(edition => edition.Id)
                .Select(edition => new { edition.Id, edition.RequestedSearchUtc })
                .ToListAsync(cancellationToken);
            foreach (var job in jobs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var jobScope = scopeFactory.CreateScope();
                var jobConfiguration = jobScope.ServiceProvider.GetRequiredService<IConfigurationService>();
                if ((await jobConfiguration.GetApplicationSettingsAsync()).PauseAutomaticSearch)
                {
                    break;
                }

                var search = jobScope.ServiceProvider.GetRequiredService<IEditionSearchService>();
                DateTime? retryAt;
                try
                {
                    retryAt = (await search.SearchAndDownloadAsync(job.Id, cancellationToken)).RetrySearchUtc;
                }
                catch (IndexerUnavailableException exception)
                {
                    retryAt = DateTime.UtcNow + (exception.RetryAfter ?? TimeSpan.FromHours(1));
                }
                catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException or StackOverflowException))
                {
                    logger.LogError(exception, "Automatic search failed for edition {EditionId}", job.Id);
                    retryAt = DateTime.UtcNow.AddHours(1);
                }

                var editionQuery = db.BookEditions.Where(edition => edition.Id == job.Id
                    && edition.RequestedSearchUtc == job.RequestedSearchUtc);
                var next = retryAt ?? DateTime.UtcNow.AddHours(6);
                if (job.RequestedSearchUtc.HasValue)
                {
                    await editionQuery.ExecuteUpdateAsync(update => update
                        .SetProperty(edition => edition.RequestedSearchUtc, retryAt)
                        .SetProperty(edition => edition.NextSearchTime, edition =>
                            edition.NextSearchTime > next ? edition.NextSearchTime : next), cancellationToken);
                }
                else
                {
                    await editionQuery.Where(edition => edition.NextSearchTime == null || edition.NextSearchTime < next)
                        .ExecuteUpdateAsync(update => update.SetProperty(edition => edition.NextSearchTime, next), cancellationToken);
                }
            }
        }
    }
}
