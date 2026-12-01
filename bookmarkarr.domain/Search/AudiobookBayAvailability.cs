/* Bookmarkarr is licensed under the GNU AGPL v3 or later. */
using System.ComponentModel.DataAnnotations;

namespace Bookmarkarr.Domain.Search;

/// <summary>Shared, durable refusal state for all AudioBook Bay indexer entries.</summary>
public sealed class AudiobookBayAvailability
{
    public int Id { get; set; } = 1;
    public DateTime? UnavailableUntilUtc { get; set; }
    public int ConsecutiveFailures { get; set; }
    [MaxLength(300)] public string? LastFailureReason { get; set; }
}
