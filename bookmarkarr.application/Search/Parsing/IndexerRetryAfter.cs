/* Bookmarkarr is licensed under the GNU AGPL v3 or later. */
using System.Net.Http.Headers;

namespace Bookmarkarr.Application.Search.Parsing;

public static class IndexerRetryAfter
{
    public static TimeSpan? Read(RetryConditionHeaderValue? header)
    {
        var wait = header?.Delta ?? (header?.Date - DateTimeOffset.UtcNow);
        return wait > TimeSpan.Zero ? wait : null;
    }
}
