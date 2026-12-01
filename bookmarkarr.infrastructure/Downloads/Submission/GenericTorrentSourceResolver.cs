/*
 * Bookmarkarr - Audiobook Management System
 * Copyright (C) 2024-2026 Bookmarkarr Contributors
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 */

using Bookmarkarr.Infrastructure.Torrents;

namespace Bookmarkarr.Infrastructure.Downloads.Submission;

public sealed class GenericTorrentSourceResolver(
    ITorrentFileDownloader torrentFileDownloader,
    ITorrentMetadataService metadataService,
    IIndexerRepository? indexers = null,
    IIndexerQuotaService? quota = null,
    ISearchThrottle? throttle = null) : IDownloadSourceResolver
{
    public int Priority => 0;

    public bool CanResolve(TrustedDownloadCandidate candidate)
        => candidate.SourceDescriptor.Protocol == DownloadProtocol.Torrent;

    public async Task<PreparedDownloadSubmission> ResolveAsync(
        TrustedDownloadCandidate candidate,
        string? provisionalDownloadId,
        CancellationToken cancellationToken)
    {
        var bytesLocator = Find(candidate, DownloadSourceLocatorKind.TorrentBytes);
        var magnet = Find(candidate, DownloadSourceLocatorKind.Magnet);
        var torrentUrl = Find(candidate, DownloadSourceLocatorKind.TorrentUrl);
        byte[]? bytes = null;
        if (!string.IsNullOrWhiteSpace(bytesLocator))
        {
            try
            {
                bytes = Convert.FromBase64String(bytesLocator);
            }
            catch (FormatException exception)
            {
                throw new DownloadClientSubmissionException(
                    "The cached torrent metadata is invalid.",
                    exception);
            }
        }

        if (bytes == null && string.IsNullOrWhiteSpace(magnet) && !string.IsNullOrWhiteSpace(torrentUrl))
        {
            var downloaded = await DownloadAsync(candidate, torrentUrl, cancellationToken);
            bytes = downloaded.TorrentBytes;
            magnet = downloaded.HasMagnet ? downloaded.MagnetUri : magnet;
            if (downloaded.IsEmpty)
            {
                throw new DownloadClientSubmissionException(
                    downloaded.FailureReason ?? "Torrent metadata could not be downloaded.");
            }
        }

        var original = torrentUrl ?? magnet ?? candidate.Id;
        return metadataService.Prepare(
            candidate,
            bytes,
            magnet,
            original,
            candidate.SourceDescriptor.FileName);
    }

    private async Task<TorrentDownloadResult> DownloadAsync(
        TrustedDownloadCandidate candidate, string url, CancellationToken ct)
    {
        var indexer = indexers != null && candidate.SourceDescriptor.IndexerId is { } id
            ? await indexers.GetByIdAsync(id, ct)
            : null;
        if (indexer == null || !AudiobookBayPolicy.IsAudiobookBay(indexer))
        {
            return await torrentFileDownloader.DownloadAsync(url, ct);
        }

        if (quota == null || throttle == null)
        {
            throw new DownloadClientSubmissionException("AudioBook Bay request limits are unavailable.");
        }
        var cooldown = await quota.GetCooldownAsync(indexer.Id, ct);
        if (cooldown != null)
        {
            throw IndexerUnavailableException.CoolingDown(indexer.Name, cooldown.UntilUtc - DateTime.UtcNow, cooldown.Reason);
        }

        using var lease = await throttle.AcquireTorrentRequestAsync(indexer.Name, ct);
        var result = await torrentFileDownloader.DownloadMeteredAsync(url, async token =>
        {
            if (!await quota.TryConsumeAsync(indexer.Id, IndexerQuotaPurpose.Grab, token))
            {
                throw IndexerUnavailableException.QuotaExhausted(indexer.Name,
                    await quota.TimeUntilAvailableAsync(indexer.Id, IndexerQuotaPurpose.Grab, token));
            }
        }, ct);

        if (result.IsEmpty)
        {
            await quota.RecordFailureAsync(indexer.Id, result.Refused, result.RetryAfter,
                result.FailureReason ?? "AudioBook Bay detail request failed.", ct);
        }
        else
        {
            await quota.RecordSuccessAsync(indexer.Id, ct);
        }
        return result;
    }

    private static string? Find(
        TrustedDownloadCandidate candidate,
        DownloadSourceLocatorKind kind)
        => candidate.SourceDescriptor.Locators.FirstOrDefault(locator => locator.Kind == kind)?.Value;
}
