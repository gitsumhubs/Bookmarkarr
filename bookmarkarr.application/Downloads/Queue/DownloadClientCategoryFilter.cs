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

namespace Bookmarkarr.Application.Downloads.Queue;

public static class DownloadClientCategoryFilter
{
    public static string? GetConfiguredCategory(DownloadClientConfiguration client)
    {
        if (client == null) return null;

        var categories = new[]
        {
            client.Category,
            client.GetMediaCategory(EditionMediaType.Audiobook),
            client.GetMediaCategory(EditionMediaType.Ebook)
        }.Select(category => category?.Trim())
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var joined = string.Join('|', categories);
        return joined.Length == 0 ? null : joined;
    }

    public static bool Matches(string? configuredCategory, string? itemCategory)
    {
        if (string.IsNullOrWhiteSpace(configuredCategory))
        {
            return true;
        }

        var item = (itemCategory ?? string.Empty).Trim();
        return configuredCategory
            .Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(category => string.Equals(category, item, StringComparison.OrdinalIgnoreCase));
    }

    public static bool MatchesAny(string? configuredCategory, IEnumerable<string?> itemCategories)
    {
        if (string.IsNullOrWhiteSpace(configuredCategory))
        {
            return true;
        }

        return itemCategories.Any(category => Matches(configuredCategory, category));
    }
}
