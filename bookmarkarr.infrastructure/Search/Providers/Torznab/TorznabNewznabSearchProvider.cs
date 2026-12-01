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
using Bookmarkarr.Application.Search.Parsing;

namespace Bookmarkarr.Infrastructure.Search.Providers.Torznab;

/// <summary>
/// Search provider for Torznab and Newznab compatible indexers.
/// Supports both torrent and usenet indexers using the standard Torznab/Newznab XML API.
/// </summary>
public partial class TorznabNewznabSearchProvider : IIndexerSearchProvider
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<TorznabNewznabSearchProvider> _logger;

    public string IndexerType => "Torznab"; // Handles both Torznab and Newznab

    public TorznabNewznabSearchProvider(
        HttpClient httpClient,
        ILogger<TorznabNewznabSearchProvider> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<List<IndexerSearchResult>> SearchAsync(
        Indexer indexer,
        string query,
        string? category = null,
        SearchRequest? request = null)
    {
        try
        {
            // Build Torznab/Newznab API URL (redact api keys before logging)
            var url = TorznabNewznabRequestBuilder.BuildUrl(indexer, query, category);
            var redactedUrl = LogRedaction.RedactText(url, LogRedaction.GetSensitiveValuesFromEnvironment().Concat(new[] { indexer.ApiKey ?? string.Empty }));
            _logger.LogDebug("Indexer API URL: {Url}", redactedUrl);

            // Make HTTP request with User-Agent header
            using var requestMessage = new HttpRequestMessage(HttpMethod.Get, url);
            var version = typeof(TorznabNewznabSearchProvider).Assembly.GetName().Version?.ToString() ?? "0.0.0";
            var userAgent = $"Bookmarkarr/{version}";
            requestMessage.Headers.UserAgent.ParseAdd(userAgent);

            using var response = await _httpClient.SendAsync(requestMessage);
            if (!response.IsSuccessStatusCode)
            {
                // Raising rather than returning nothing: an indexer that could not answer is not an
                // indexer that answered "no such book". Collapsing the two sent the search ladder
                // through every remaining rung against a refusing indexer and let a throttled book
                // read as unfindable.
                _logger.LogWarning("Indexer {Name} returned status {Status}", indexer.Name, response.StatusCode);

                // 429 is the plain case. 403 and 503 are how a site, or the Cloudflare in front of
                // it, turns away an address it has had enough of.
                var rateLimited = response.StatusCode is System.Net.HttpStatusCode.TooManyRequests
                    or System.Net.HttpStatusCode.Forbidden
                    or System.Net.HttpStatusCode.ServiceUnavailable;
                throw new IndexerUnavailableException(
                    indexer.Name,
                    $"{indexer.Name} returned {(int)response.StatusCode} {response.StatusCode}",
                    isRateLimited: rateLimited,
                    retryAfter: IndexerRetryAfter.Read(response.Headers.RetryAfter));
            }

            var xmlContent = await response.Content.ReadAsStringAsync();

            // Parse Torznab/Newznab XML response
            var results = await ParseTorznabResponseAsync(xmlContent, indexer, IndexerRetryAfter.Read(response.Headers.RetryAfter));
            if (results.Count == 0 && AudiobookBayPolicy.IsAudiobookBay(indexer))
            {
                await CheckBlockedProwlarrIndexerAsync(indexer);
            }

            _logger.LogInformation("Indexer {Name} returned {Count} results", indexer.Name, results.Count);
            return results;
        }
        catch (IndexerUnavailableException)
        {
            // Raised above on purpose. Catching it here turned every refusal back into "no results".
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException)
        {
            // No answer at all — refused connection, DNS, timeout — is the indexer being
            // unavailable, not the indexer having nothing.
            _logger.LogWarning(ex, "Indexer {Name} did not answer", indexer.Name);
            throw new IndexerUnavailableException(indexer.Name, $"{indexer.Name} did not answer: {ex.Message}", innerException: ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
        {
            _logger.LogError(ex, "Error searching Torznab/Newznab indexer {Name}", indexer.Name);
            throw new IndexerUnavailableException(indexer.Name, $"{indexer.Name} could not complete the search.", innerException: ex);
        }
    }

    private string BuildTorznabUrl(Indexer indexer, string query, string? category)
    {
        return TorznabNewznabRequestBuilder.BuildUrl(indexer, query, category);
    }

}
