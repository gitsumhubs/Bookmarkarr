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

namespace Bookmarkarr.Infrastructure.Images.Validation
{
    public class CoverImageHeaderProbe : ICoverImageProbe
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<CoverImageHeaderProbe> _logger;

        public CoverImageHeaderProbe(HttpClient httpClient, ILogger<CoverImageHeaderProbe> logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public async Task<ImageDimensions?> ProbeAsync(string url, CancellationToken cancellationToken = default)
        {
            try
            {
                using var resp = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!resp.IsSuccessStatusCode)
                    return null;

                await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken);
                var header = new byte[256 * 1024];
                var length = 0;
                while (length < header.Length)
                {
                    var size = await stream.ReadAsync(header.AsMemory(length, Math.Min(4096, header.Length - length)), cancellationToken);
                    if (size == 0)
                    {
                        break;
                    }

                    length += size;
                    var dimensions = ImageHeaderDimensions.Identify(header.AsSpan(0, length));
                    if (dimensions != null)
                    {
                        return dimensions;
                    }
                }
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogDebug(ex, "Failed to measure image dimensions for cover {Url}", url);
                return null;
            }
        }
    }
}
