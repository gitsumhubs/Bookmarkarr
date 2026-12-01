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


namespace Bookmarkarr.Infrastructure.Search.Providers.Torznab;

internal static class TorznabNewznabRequestBuilder
{
    public static string BuildUrl(Indexer indexer, string query, string? category)
    {
        var url = indexer.Url.TrimEnd('/');

        // Don't append /api if URL already ends with it (e.g., Prowlarr proxy URLs)
        var apiPath = url.EndsWith("/api", StringComparison.OrdinalIgnoreCase)
            ? ""
            : indexer.Implementation.ToLower() switch
            {
                "torznab" => "/api",
                "newznab" => "/api",
                _ => "/api"
            };

        var queryParams = new List<string>
        {
            $"t=search",
            $"q={Uri.EscapeDataString(query)}"
        };

        // Add API key if provided
        if (!string.IsNullOrEmpty(indexer.ApiKey))
        {
            queryParams.Add($"apikey={Uri.EscapeDataString(indexer.ApiKey)}");
        }

        var categories = ParseCategories(category);
        if (categories.Length == 0)
        {
            categories = ParseCategories(indexer.Categories);
        }
        if (categories.Length > 0)
        {
            queryParams.Add($"cat={Uri.EscapeDataString(string.Join(',', categories))}");
        }

        // Add limit
        queryParams.Add("limit=100");

        // Request extended info for Newznab/Torznab indexers to include grabs/snatches and other attributes when available
        if (!string.IsNullOrEmpty(indexer.Implementation) && (indexer.Implementation.Equals("newznab", StringComparison.OrdinalIgnoreCase) || indexer.Implementation.Equals("torznab", StringComparison.OrdinalIgnoreCase)))
        {
            queryParams.Add("extended=1");
        }

        return $"{url}{apiPath}?{string.Join("&", queryParams)}";
    }

    private static string[] ParseCategories(string? categories) =>
        (categories ?? string.Empty).Trim().Trim('[', ']')
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => value.Trim('"'))
            .Where(value => int.TryParse(value, out var category) && category > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
