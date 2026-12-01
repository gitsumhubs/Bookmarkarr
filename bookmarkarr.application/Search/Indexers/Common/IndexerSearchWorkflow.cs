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

using Microsoft.Extensions.Logging;
using Bookmarkarr.Application.Search.Filters;

namespace Bookmarkarr.Application.Search.Indexers.Common;

public class IndexerSearchWorkflow
{
    private readonly HttpClient _httpClient;
    private readonly IConfigurationService _configurationService;
    private readonly IIndexerRepository _indexerRepository;
    private readonly IEnumerable<IIndexerSearchProvider> _searchProviders;
    private readonly IndexerAdditionalSettingsParser _additionalSettingsParser;
    private readonly TorznabResponseParser _torznabResponseParser;
    private readonly ILogger<IndexerSearchWorkflow> _logger;

    private readonly IIndexerQuotaService? _quotaService;
    private readonly ISearchThrottle? _searchThrottle;

    public IndexerSearchWorkflow(
        HttpClient httpClient,
        IConfigurationService configurationService,
        IIndexerRepository indexerRepository,
        IEnumerable<IIndexerSearchProvider> searchProviders,
        IndexerAdditionalSettingsParser additionalSettingsParser,
        ILogger<IndexerSearchWorkflow> logger,
        IHtmlTextExtractor? htmlTextExtractor = null,
        IIndexerQuotaService? quotaService = null,
        ISearchThrottle? searchThrottle = null)
    {
        _httpClient = httpClient;
        _configurationService = configurationService;
        _indexerRepository = indexerRepository;
        _searchProviders = searchProviders;
        _additionalSettingsParser = additionalSettingsParser;
        _logger = logger;
        _quotaService = quotaService;
        _searchThrottle = searchThrottle;
        _torznabResponseParser = new TorznabResponseParser(httpClient, logger, htmlTextExtractor);
    }

    public async Task<List<IndexerSearchResult>> SearchIndexersAsync(
        string query,
        string? category = null,
        SearchSortBy sortBy = SearchSortBy.Seeders,
        SearchSortDirection sortDirection = SearchSortDirection.Descending,
        bool isAutomaticSearch = false,
        SearchRequest? request = null)
        => (await SearchIndexersWithOutcomeAsync(query, category, isAutomaticSearch, request)).Results;

    /// <summary>
    /// Searches the enabled indexers of one protocol and keeps apart the two things an empty list
    /// used to hide: an indexer that had nothing, and an indexer that could not be asked.
    /// </summary>
    public async Task<IndexerSearchOutcome> SearchIndexersWithOutcomeAsync(
        string query,
        string? category = null,
        bool isAutomaticSearch = false,
        SearchRequest? request = null,
        IndexerProtocolFilter protocol = IndexerProtocolFilter.Any)
    {
        var enabled = await _indexerRepository.GetEnabledAsync(isAutomaticSearch);
        var indexers = enabled
            .Where(indexer => request?.ContentType != SearchContentType.Ebook || !AudiobookBayPolicy.IsAudiobookBay(indexer))
            .Where(indexer => protocol switch
            {
                IndexerProtocolFilter.Usenet => !IndexerProtocol.IsTorrent(indexer),
                IndexerProtocolFilter.Torrent => IndexerProtocol.IsTorrent(indexer),
                _ => true
            })
            .DistinctBy(indexer => AudiobookBayPolicy.IsAudiobookBay(indexer) ? 0 : indexer.Id)
            .ToList();
        _logger.LogInformation("Searching {Count} enabled indexers for query: {Query}", indexers.Count, query);

        if (indexers.Count == 0)
        {
            // Placeholder results are for a person looking at an empty install. An unattended
            // search must never be handed something invented that it could go on to grab.
            if (enabled.Count == 0 && !isAutomaticSearch)
            {
                _logger.LogWarning("No indexers configured, returning mock results for query: {Query}", query);
                return new IndexerSearchOutcome(GenerateMockIndexerResults(query), [], 0);
            }

            return IndexerSearchOutcome.Empty;
        }

        var unavailable = new List<IndexerUnavailability>();
        var results = new List<IndexerSearchResult>();
        foreach (var indexer in indexers)
        {
            try
            {
                _logger.LogInformation("Searching indexer {Name} ({Type}) for query: {Query}", indexer.Name, indexer.Type, query);
                var perIndexerRequest = ApplyIndexerMamOptions(indexer, request);
                var indexerResults = await SearchIndexerAsync(
                    indexer,
                    query,
                    category,
                    perIndexerRequest,
                    isAutomaticSearch ? IndexerQuotaPurpose.AutomaticSearch : IndexerQuotaPurpose.InteractiveSearch);
                _logger.LogInformation("Found {Count} results from indexer {Name}", indexerResults.Count, indexer.Name);
                results.AddRange(indexerResults);
            }
            catch (IndexerUnavailableException ex)
            {
                // One indexer being throttled or down must not fail the others, but it is reported
                // as what it is rather than as an empty result set.
                _logger.LogWarning(
                    "Indexer {Name} unavailable for query {Query}: {Reason}{RateLimited}",
                    indexer.Name,
                    query,
                    ex.Message,
                    ex.IsRateLimited ? " (rate limited)" : string.Empty);
                unavailable.Add(new IndexerUnavailability(indexer.Name, ex.Message, ex.IsRateLimited, ex.RetryAfter));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Error searching indexer {Name} for query: {Query}", indexer.Name, query);
            }
        }
        _logger.LogInformation("Total {Count} results from all indexers for query: {Query}", results.Count, query);

        return new IndexerSearchOutcome(
            results.OrderByDescending(r => r.Seeders ?? 0).ThenByDescending(r => r.PublishedDate).ToList(),
            unavailable,
            indexers.Count);
    }

    public async Task<List<SearchResult>> SearchByApiAsync(string apiId, string query, string? category = null)
    {
        try
        {
            var indexer = await GetIndexerByApiIdAsync(apiId);

            if (indexer == null)
            {
                _logger.LogWarning("Indexer not found for apiId: {ApiId}", apiId);
                return new List<SearchResult>();
            }

            if (!indexer.IsEnabled)
            {
                _logger.LogWarning("Indexer {IndexerName} (apiId: {ApiId}) is not enabled", indexer.Name, apiId);
                return new List<SearchResult>();
            }

            var req = new SearchRequest();
            var mamOpts = _additionalSettingsParser.ParseMamOptions(indexer.AdditionalSettings);
            if (mamOpts != null) req.MyAnonamouse = mamOpts;

            var idxResults = await SearchIndexerAsync(indexer, query, category, req);
            return idxResults.Select(SearchResultConverters.ToSearchResult).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
        {
            _logger.LogError(ex, "Error searching indexer {ApiId} for query: {Query}", apiId, query);
            return new List<SearchResult>();
        }
    }

    public Task<List<IndexerSearchResult>> SearchIndexerOnceAsync(Indexer indexer, string query) =>
        SearchIndexerAsync(indexer, query, request: new SearchRequest { ContentType = SearchContentType.Audiobook });

    public async Task<List<IndexerSearchResult>> SearchIndexerResultsAsync(
        string apiId,
        string query,
        string? category = null,
        SearchRequest? request = null)
    {
        try
        {
            var indexer = await GetIndexerByApiIdAsync(apiId);

            if (indexer == null || !indexer.IsEnabled)
            {
                _logger.LogWarning("Indexer not found or disabled for apiId: {ApiId}", apiId);
                return new List<IndexerSearchResult>();
            }

            if (request?.ContentType == SearchContentType.Ebook && AudiobookBayPolicy.IsAudiobookBay(indexer))
            {
                return [];
            }

            request = ApplyIndexerMamOptions(indexer, request);

            // The typed query runs first and is returned whenever it finds anything, so a working
            // search is never second-guessed. Only a genuinely empty result walks the broader rungs
            // — the same ones automatic search uses — because manual search otherwise had no
            // fallbacks at all and could return nothing for a book automatic search finds easily.
            var candidates = DownloadSearchQueryBuilder.BuildFreeTextCandidates(query);
            if (candidates.Count == 0)
            {
                return await SearchIndexerAsync(indexer, query, category, request);
            }

            for (var attempt = 0; attempt < candidates.Count; attempt++)
            {
                var candidate = candidates[attempt];
                var results = await SearchIndexerAsync(indexer, candidate, category, request);
                if (results.Count > 0)
                {
                    if (attempt > 0)
                    {
                        _logger.LogInformation(
                            "Indexer {ApiId} returned nothing for '{Query}'; '{Candidate}' found {Count} result(s)",
                            apiId,
                            query,
                            candidate,
                            results.Count);
                    }

                    return results;
                }
            }

            return [];
        }
        catch (IndexerUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
        {
            _logger.LogError(ex, "Error searching indexer {ApiId} for query: {Query}", apiId, query);
            return new List<IndexerSearchResult>();
        }
    }

    public async Task<bool> TestApiConnectionAsync(string apiId)
    {
        try
        {
            var apiConfig = await _configurationService.GetApiConfigurationAsync(apiId);
            if (apiConfig == null) return false;

            var response = await _httpClient.GetAsync(apiConfig.BaseUrl);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
        {
            _logger.LogError(ex, "Error testing API connection for {ApiId}", apiId);
            return false;
        }
    }

    public async Task<List<IndexerSearchResult>> ParseTorznabResponseAsync(string xmlContent, Indexer indexer)
    {
        return await _torznabResponseParser.ParseAsync(xmlContent, indexer);
    }

    private async Task<Indexer?> GetIndexerByApiIdAsync(string apiId)
    {
        return int.TryParse(apiId, out var indexerId)
            ? await _indexerRepository.GetByIdAsync(indexerId)
            : await _indexerRepository.GetByNameAsync(apiId);
    }

    private SearchRequest? ApplyIndexerMamOptions(Indexer indexer, SearchRequest? request)
    {
        if (request?.MyAnonamouse != null)
            return request;

        var mam = _additionalSettingsParser.ParseMamOptions(indexer.AdditionalSettings);
        if (mam == null)
            return request;

        request ??= new SearchRequest();
        request.MyAnonamouse = mam;
        return request;
    }

    private async Task<List<IndexerSearchResult>> SearchIndexerAsync(
        Indexer indexer,
        string query,
        string? category = null,
        SearchRequest? request = null,
        IndexerQuotaPurpose purpose = IndexerQuotaPurpose.InteractiveSearch)
    {
        // Asked before joining the queue: an indexer that is cooling down after a refusal, or has
        // no budget left, is answered here without a request and without a minute spent waiting
        // for a turn that would be refused anyway.
        if (_quotaService != null)
        {
            var cooldown = await _quotaService.GetCooldownAsync(indexer.Id);
            if (cooldown != null)
            {
                throw IndexerUnavailableException.CoolingDown(indexer.Name, cooldown.UntilUtc - DateTime.UtcNow, cooldown.Reason);
            }

            var budgetWait = await _quotaService.TimeUntilAvailableAsync(indexer.Id, purpose);
            if (budgetWait.HasValue)
            {
                throw IndexerUnavailableException.QuotaExhausted(indexer.Name, budgetWait);
            }
        }

        // Torrent sites are the ones that ban, so they are the ones that queue: one request at a
        // time, a minute apart. Usenet indexers fall straight through and answer at once, which is
        // what lets a manual search show NZB results while the torrent half is still waiting.
        using IDisposable? throttleLease = _searchThrottle != null && IndexerProtocol.IsTorrent(indexer)
            ? await _searchThrottle.AcquireTorrentRequestAsync(indexer.Name)
            : null;

        // Charged after the wait, so a request that queued is counted against the hour it is
        // actually sent in. The budget is spent in site requests: a paginated search costs a page
        // each, and a refused request never reaches a site that bans by IP.
        if (_quotaService != null && !await _quotaService.TryConsumeAsync(indexer.Id, purpose))
        {
            var wait = await _quotaService.TimeUntilAvailableAsync(indexer.Id, purpose);
            throw IndexerUnavailableException.QuotaExhausted(indexer.Name, wait);
        }

        try
        {
            query = IndexerQuerySanitizer.Sanitize(query);
            _logger.LogInformation("Searching indexer {Name} ({Implementation}) for: {Query}", indexer.Name, indexer.Implementation, query);

            var fallbackName = GetFallbackIndexerName(indexer);
            var provider = _searchProviders.FirstOrDefault(p =>
                p.IndexerType.Equals(indexer.Implementation, StringComparison.OrdinalIgnoreCase) ||
                (p.IndexerType.Equals("Torznab", StringComparison.OrdinalIgnoreCase)
                 && indexer.Implementation.Equals("Newznab", StringComparison.OrdinalIgnoreCase)));

            if (provider == null)
            {
                _logger.LogWarning("No provider found for indexer type: {Implementation}", indexer.Implementation);
                return new List<IndexerSearchResult>();
            }

            var providerResults = await provider.SearchAsync(indexer, query, category, request);
            if (_quotaService != null && (indexer.ConsecutiveFailures > 0 || AudiobookBayPolicy.IsAudiobookBay(indexer)))
            {
                await _quotaService.RecordSuccessAsync(indexer.Id);
            }

            foreach (var r in providerResults.Where(r => string.IsNullOrWhiteSpace(r.Source)))
            {
                r.Source = fallbackName;
            }

            var contentType = request?.ContentType ?? SearchContentType.Audiobook;
            var filteredResults = providerResults
                .Where(result => SearchContentTypeClassifier.IsAllowed(result, contentType))
                .ToList();

            var removedCount = providerResults.Count - filteredResults.Count;
            if (removedCount > 0)
            {
                _logger.LogInformation(
                    "Filtered {Count} non-{ContentType} results from indexer {Name}",
                    removedCount,
                    contentType,
                    indexer.Name);
            }

            return filteredResults;
        }
        catch (IndexerUnavailableException ex)
        {
            // Not swallowed. The refusal is remembered so the next request is not sent either,
            // and it travels up so the caller stops its ladder instead of trying the next rung.
            if (_quotaService != null)
            {
                var until = await _quotaService.RecordFailureAsync(indexer.Id, ex.IsRateLimited, ex.RetryAfter, ex.Message);
                _logger.LogWarning("Indexer {Name} will not be asked again before {Until:u}: {Reason}", indexer.Name, until, ex.Message);
            }

            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
        {
            _logger.LogError(ex, "Error searching indexer {Name}", indexer.Name);
            return new List<IndexerSearchResult>();
        }
    }

    private static string GetFallbackIndexerName(Indexer indexer)
    {
        if (!string.IsNullOrWhiteSpace(indexer.Name))
            return indexer.Name;

        if (!string.IsNullOrWhiteSpace(indexer.Implementation))
            return indexer.Implementation;

        try
        {
            var baseUrl = indexer.Url?.TrimEnd('/') ?? string.Empty;
            var baseUri = new Uri(baseUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? baseUrl : "https://" + baseUrl);
            return baseUri.Host;
        }
        catch (Exception caughtEx) when (caughtEx is not OperationCanceledException && caughtEx is not OutOfMemoryException && caughtEx is not StackOverflowException)
        {
            return "Indexer";
        }
    }

    private List<IndexerSearchResult> GenerateMockIndexerResults(string query)
    {
        return GenerateMockIndexerResults(query, "Mock Indexer", "Torrent");
    }

    private List<IndexerSearchResult> GenerateMockIndexerResults(string query, string indexerName, string indexerType)
    {
        var random = new Random();
        var results = new List<IndexerSearchResult>();
        var isUsenet = indexerType.Equals("Usenet", StringComparison.OrdinalIgnoreCase);

        _logger.LogInformation("Generating {Count} mock {Type} results for indexer {IndexerName}", 5, indexerType, indexerName);

        for (int i = 0; i < 5; i++)
        {
            var result = new IndexerSearchResult
            {
                Id = Guid.NewGuid().ToString(),
                Title = $"{query} - Quality {i + 1}",
                Artist = "Various Authors",
                Album = $"{query} Series",
                Category = "Audiobook",
                Size = random.Next(200_000_000, 1_500_000_000),
                Seeders = isUsenet ? 0 : random.Next(5, 100),
                Leechers = isUsenet ? 0 : random.Next(0, 20),
                Source = indexerName,
                PublishedDate = DateTime.UtcNow.AddDays(-random.Next(1, 365)).ToString("o"),
                Quality = i switch
                {
                    0 => "MP3 64kbps",
                    1 => "MP3 128kbps",
                    2 => "MP3 192kbps",
                    3 => "M4B 128kbps",
                    _ => "FLAC"
                },
                Format = i >= 3 ? "M4B" : "MP3",
                Language = "English"
            };

            if (isUsenet)
            {
                result.NzbUrl = $"https://{indexerName.ToLowerInvariant()}.example.com/api/nzb/{Guid.NewGuid():N}";
                result.MagnetLink = string.Empty;
                result.TorrentUrl = string.Empty;
            }
            else
            {
                result.MagnetLink = $"magnet:?xt=urn:btih:{Guid.NewGuid():N}";
                result.NzbUrl = string.Empty;
            }

            results.Add(result);
        }

        return results;
    }
}
