/* Bookmarkarr is licensed under the GNU AGPL v3 or later. */
using System.Text.Json;

namespace Bookmarkarr.Infrastructure.Search.Providers.Torznab;

public partial class TorznabNewznabSearchProvider
{
    private async Task CheckBlockedProwlarrIndexerAsync(Indexer indexer)
    {
        var isProwlarr = AudiobookBayPolicy.HasProviderIdentity(indexer.AdditionalSettings)
            || indexer.Name.EndsWith(" (Prowlarr)", StringComparison.OrdinalIgnoreCase);
        if (!isProwlarr || !Uri.TryCreate(indexer.Url, UriKind.Absolute, out var uri)
            || string.IsNullOrWhiteSpace(indexer.ApiKey))
        {
            return;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }
        var slash = path.LastIndexOf('/');
        if (slash < 0 || !int.TryParse(path[(slash + 1)..], out var providerId))
        {
            return;
        }

        var statusUri = new UriBuilder(uri) { Path = path[..slash] + "/api/v1/indexerstatus", Query = "", Fragment = "" };
        using var request = new HttpRequestMessage(HttpMethod.Get, statusUri.Uri);
        request.Headers.Add("X-Api-Key", indexer.ApiKey);
        using var response = await _httpClient.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            throw new IndexerUnavailableException(indexer.Name, "Prowlarr could not verify the empty AudioBook Bay feed.");
        }

        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        foreach (var status in payload.RootElement.EnumerateArray())
        {
            if (!status.TryGetProperty("indexerId", out var id) || !id.TryGetInt32(out var value) || value != providerId
                || !status.TryGetProperty("disabledTill", out var disabled) || !disabled.TryGetDateTimeOffset(out var until))
            {
                continue;
            }

            var wait = until - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                throw IndexerUnavailableException.CoolingDown(indexer.Name, wait, "Prowlarr reported an upstream failure.");
            }
        }
    }
}
