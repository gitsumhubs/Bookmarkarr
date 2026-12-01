/* Bookmarkarr is licensed under the GNU AGPL v3 or later. */
using System.Net;
using System.Net.Http.Headers;
using Bookmarkarr.Infrastructure.Search.Providers.Torznab;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bookmarkarr.Tests.Features.Infrastructure.Search;

public sealed class TorznabFeedAvailabilityTests
{
    private static readonly Indexer Indexer = new()
    {
        Name = "AudioBook Bay",
        Url = "http://prowlarr.invalid/2/api",
        Type = "Torrent",
        Implementation = "Torznab",
        Categories = "[3030]"
    };

    [Theory]
    [InlineData("<error code='429' description='Wait' />")]
    [InlineData("<html><body>Please slow down</body></html>")]
    public async Task AnErrorBodyIsNotAnEmptyFeed(string body)
    {
        using var http = new HttpClient(new FixtureHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent(body) }));
        var provider = new TorznabNewznabSearchProvider(http, NullLogger<TorznabNewznabSearchProvider>.Instance);

        var refusal = await Assert.ThrowsAsync<IndexerUnavailableException>(() => provider.SearchAsync(Indexer, "Title"));
        Assert.True(refusal.IsRateLimited);
    }

    [Fact]
    public async Task ValidEmptyFeedUsesNumericIndexerCategoriesAndAnHttpDateIsHonoured()
    {
        using var http = new HttpClient(new FixtureHandler(request =>
        {
            Assert.Contains("cat=3030", request.RequestUri!.Query);
            return new(HttpStatusCode.OK) { Content = new StringContent("<rss><channel /></rss>") };
        }));
        var provider = new TorznabNewznabSearchProvider(http, NullLogger<TorznabNewznabSearchProvider>.Instance);
        Assert.Empty(await provider.SearchAsync(Indexer, "Title", "audiobooks"));

        using var refused = new HttpClient(new FixtureHandler(_ => new(HttpStatusCode.TooManyRequests)
        {
            Headers = { RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddHours(2)) }
        }));
        provider = new TorznabNewznabSearchProvider(refused, NullLogger<TorznabNewznabSearchProvider>.Instance);
        var error = await Assert.ThrowsAsync<IndexerUnavailableException>(() => provider.SearchAsync(Indexer, "Title"));
        Assert.InRange(error.RetryAfter!.Value, TimeSpan.FromMinutes(119), TimeSpan.FromMinutes(121));
    }

    private sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(reply(request));
    }
}
