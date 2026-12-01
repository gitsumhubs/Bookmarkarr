using System.ComponentModel.DataAnnotations.Schema;
using Bookmarkarr.Domain.Common;

namespace Bookmarkarr.Domain.Configuration
{
    public class ApplicationSettings
    {
        public int Version { get; set; }
        public int Id { get; set; } = 1; // Singleton pattern - only one settings record
        public string OutputPath
        {
            get
            {
                // TODO: Should be put on the set operation with appropriate DB migration to normalize existing data
                return FileUtils.NormalizeStoredPath(field);
            }
            set;
        } = string.Empty;

        // Folder naming pattern (base directory structure)
        // Available variables:
        // {Author} - Audiobook author
        // {Narrator} - Narrator name(s)
        // {Series} - Series name (if applicable)
        // {SeriesNumber} - Position in series (e.g., "1", "2")
        // {Title} - Book/audiobook title
        // {Subtitle} - Book subtitle
        // {Edition} - User-defined edition label
        // {Publisher} - Publisher name
        // {Language} - Metadata language
        // {Asin} - Audible ASIN
        // {Year} - Publication year
        public string FolderNamingPattern { get; set; } = "{Author}/{Series}/{Title}";

        // File naming pattern for SINGLE-FILE imports (one audio file per audiobook)
        // Available variables:
        // {Author} - Audiobook author
        // {Narrator} - Narrator name(s)
        // {Series} - Series name (if applicable)
        // {SeriesNumber} - Position in series (e.g., "1", "2")
        // {Title} - Book/audiobook title
        // {Subtitle} - Book subtitle
        // {Edition} - User-defined edition label
        // {Publisher} - Publisher name
        // {Language} - Metadata language
        // {Asin} - Audible ASIN
        // {Year} - Publication year
        // {Quality} - Audio quality (e.g., "64kbps mp3")
        public string FileNamingPattern { get; set; } = "{Title}";

        // File naming pattern for MULTI-FILE imports (multiple audio files per audiobook)
        // Use {DiskNumber} or {DiskNumber:00}, {ChapterNumber} or {ChapterNumber:00} to differentiate files
        // Available variables:
        // {Author} - Audiobook author
        // {Narrator} - Narrator name(s)
        // {Series} - Series name (if applicable)
        // {SeriesNumber} - Position in series (e.g., "1", "2")
        // {Title} - Book/audiobook title
        // {Subtitle} - Book subtitle
        // {Edition} - User-defined edition label
        // {Publisher} - Publisher name
        // {Language} - Metadata language
        // {Asin} - Audible ASIN
        // {DiskNumber} or {DiskNumber:00} - Disk/part number (00 = zero-padded)
        // {ChapterNumber} or {ChapterNumber:00} - Chapter number (00 = zero-padded)
        // {Year} - Publication year
        // {Quality} - Audio quality (e.g., "64kbps mp3")
        public string MultiFileNamingPattern { get; set; } = "{Title}-{DiskNumber:00}-{ChapterNumber:00}";

        /// <summary>
        /// Library-wide default: when true, imported files keep the filenames they arrived with.
        /// </summary>
        /// <remarks>
        /// Folder placement is unaffected — only the filename is left alone. A release name is the
        /// only provenance many files carry, and for a single-file book renaming it buys nothing.
        ///
        /// The cost falls on multi-file releases: players and Audiobookshelf order tracks by
        /// filename, and source names are frequently unsortable ("part1, part10, part2"), which
        /// <see cref="MultiFileNamingPattern"/> exists to normalize. Leaving names alone can
        /// therefore scramble playback order for a multi-part book.
        ///
        /// Defaults to false so existing libraries keep the behaviour they were built with.
        /// A book may override this either way via <c>Audiobook.DisableFileRenamingOverride</c>.
        /// </remarks>
        public bool DisableFileRenaming { get; set; }

        public bool EnableMetadataProcessing { get; set; } = true;
        public bool EnableCoverArtDownload { get; set; } = true;
        public string AudnexusApiUrl { get; set; } = "https://api.audnex.us";
        public int MaxConcurrentDownloads { get; set; } = 3;
        public int PollingIntervalSeconds { get; set; } = 30;
        public bool EnableNotifications { get; set; } = false;
        /// <summary>
        /// Extensions accepted when importing into an <b>audiobook</b> edition.
        /// Empty falls back to the built-in audio set.
        /// </summary>
        /// <remarks>
        /// Audiobook and ebook extensions are configured separately and applied by
        /// media type, so adding an ebook format here would not let ebooks through an
        /// audiobook import path - it would only risk accepting the wrong media.
        /// </remarks>
        public List<string> AllowedFileExtensions
        {
            get
            {
                return [.. FileUtils.NormalizeExtensions(field)];
            }
            set;
        } = [".mp3", ".flac", ".m4a", ".m4b", ".ogg"];

        /// <summary>
        /// Extensions accepted when importing into an <b>ebook</b> edition.
        /// Empty falls back to the built-in ebook set.
        /// </summary>
        public List<string> AllowedEbookFileExtensions
        {
            get
            {
                return [.. FileUtils.NormalizeExtensions(field)];
            }
            set;
        } = [".epub", ".azw3", ".mobi", ".pdf"];

        // Number of seconds a download must be observed in the client as "complete" before
        // the system will finalize it (stability window). Keeping a short default (10s)
        // avoids accidental long delays while still allowing this to be tuned by admins.
        public int DownloadCompletionStabilitySeconds { get; set; } = 10;

        // Retry/backoff settings for when a finalized download has no discoverable source file
        // at the time of finalization. These control how the monitor schedules retries when
        // files are still being extracted/moved by the client.
        public int MissingSourceRetryInitialDelaySeconds { get; set; } = 30;
        public int MissingSourceMaxRetries { get; set; } = 3;

        // Action to take when a download completes. Hard link where the download and the library
        // share a filesystem, so an imported book does not take its space twice; it falls back to a
        // copy where they do not. New installs only: a saved choice is never changed.
        public FileAction CompletedFileAction { get; set; } = FileAction.HardlinkCopy;

        // Whether to extract archive files (zip/rar/7z) when discovered in a completed download
        public bool ExtractArchives { get; set; } = true;

        // Maximum number of concurrent ffprobe processes during an unmatched scan.
        // Lower values reduce NAS/disk I/O pressure; higher values speed up large libraries.
        public int UnmatchedScanConcurrency { get; set; } = 2;

        // Whether to show completed downloads from external clients in the Activity view
        public bool ShowCompletedExternalDownloads { get; set; } = false;

        // Number of days to retain action history. Zero keeps history indefinitely.
        public int HistoryRetentionDays { get; set; } = 0;

        // Failed download handling settings
        public bool FailedDownloadHandlingEnabled { get; set; } = true;
        public bool FailedDownloadAutoSearch { get; set; } = false;
        public List<string> ImportBlacklistExtensions
        {
            get
            {
                return [.. FileUtils.NormalizeExtensions(field)];
            }
            set;
        } = [];

        /// <summary>
        /// Webhook URL for sending notifications (legacy single webhook).
        /// </summary>
        public string WebhookUrl { get; set; } = string.Empty;

        /// <summary>
        /// List of enabled notification triggers (legacy).
        /// </summary>
        public List<string> EnabledNotificationTriggers { get; set; } = new() { "book-added", "book-downloading", "book-available", "book-completed" };

        /// <summary>
        /// Multiple webhooks configuration (new format).
        /// </summary>
        public List<WebhookConfiguration>? Webhooks { get; set; }

        // Optional admin credentials submitted from the UI when saving settings.
        // These are NOT mapped to the ApplicationSettings table; they are used to create/update
        // a User record in the Users table via the ConfigurationService.
        /// <summary>
        /// Admin username submitted from the UI (not persisted to the settings table).
        /// </summary>
        [NotMapped]
        public string? AdminUsername { get; set; }

        [NotMapped]
        public string? AdminPassword { get; set; }

        // Discord bot integration settings (used by external Discord bot or interactions)
        /// <summary>
        /// Enable (persisted) Discord bot integration settings. The bot process may read these settings to
        /// automatically login / register commands.
        /// </summary>
        public bool DiscordBotEnabled { get; set; } = false;

        /// <summary>
        /// Discord Application (Client) ID for registering application commands.
        /// </summary>
        public string? DiscordApplicationId { get; set; }

        /// <summary>
        /// Optional Guild ID to register commands in a single guild for faster deployment during testing.
        /// </summary>
        public string? DiscordGuildId { get; set; }

        /// <summary>
        /// Optional Channel ID to restrict bot interactions to a single channel. If set, the bot
        /// will ignore interactions from other channels unless the bot configuration allows it.
        /// </summary>
        public string? DiscordChannelId { get; set; }

        /// <summary>
        /// Bot token used by an external bot process to authenticate to Discord.
        /// NOTE: Storing tokens in the database has security implications. Consider using a secrets manager
        /// for production deployments.
        /// </summary>
        public string? DiscordBotToken { get; set; }

        /// <summary>
        /// Saved Prowlarr host/URL used by the indexer import flow.
        /// </summary>
        public string? ProwlarrUrl { get; set; }

        /// <summary>
        /// Optional saved Prowlarr port used by the indexer import flow.
        /// </summary>
        public int? ProwlarrPort { get; set; }

        /// <summary>
        /// Encrypted Prowlarr API key used by the indexer import flow.
        /// </summary>
        public string? ProwlarrApiKeyEncrypted { get; set; }

        /// <summary>
        /// Operator-supplied path to Prowlarr's config directory, used when it is mounted
        /// somewhere the AudioBook Bay patch does not probe by default.
        /// </summary>
        public string? AudiobookBayDefinitionsDirectory { get; set; }

        /// <summary>
        /// Where the AudioBook Bay definition was last written. Retained so the patch can be
        /// reverted without guessing which directory was used.
        /// </summary>
        public string? AudiobookBayPatchDefinitionPath { get; set; }

        /// <summary>
        /// The Prowlarr indexer the patch created. Reverting deletes exactly this one rather than
        /// matching on a name the operator may have edited.
        /// </summary>
        public int? AudiobookBayPatchProwlarrIndexerId { get; set; }

        /// <summary>
        /// The Bookmarkarr indexer the patch repointed, and the URL it carried beforehand.
        /// Without both, a revert cannot restore the original target.
        /// </summary>
        public int? AudiobookBayPatchIndexerId { get; set; }

        /// <summary>Indexer URL replaced when the patch was applied.</summary>
        public string? AudiobookBayPatchPreviousIndexerUrl { get; set; }

        /// <summary>Page count the installed definition was rendered for.</summary>
        public int? AudiobookBayPatchPages { get; set; }

        /// <summary>
        /// Audiobookshelf base URL, used only to borrow its completed metadata matching when
        /// adopting existing library folders. Optional: adoption falls back to folder names and
        /// embedded tags when this is unset.
        /// </summary>
        public string? AudiobookshelfUrl { get; set; }

        /// <summary>
        /// Audiobookshelf API key. Stored alongside the URL and redacted on read like every other
        /// third-party credential.
        /// </summary>
        public string? AudiobookshelfApiKey { get; set; }

        /// <summary>
        /// Optional Prowlarr tag filter used by the indexer import flow.
        /// When set, only indexers with this tag are imported and the audiobook category filter is bypassed.
        /// </summary>
        public string? ProwlarrTagFilter { get; set; }

        /// <summary>
        /// Primary command group name (e.g. "request"). We'll create a slash command with this group and
        /// a subcommand for specific request types (e.g. "audiobook").
        /// </summary>
        public string? DiscordCommandGroupName { get; set; } = "request";

        /// <summary>
        /// Subcommand name for audiobooks (e.g. "audiobook"). Combined with the group this yields "/request audiobook".
        /// </summary>
        public string? DiscordCommandSubcommandName { get; set; } = "audiobook";

        /// <summary>
        /// Optional custom username for the Discord bot. If set, the bot will attempt to change its username.
        /// </summary>
        public string? DiscordBotUsername { get; set; }

        /// <summary>
        /// Optional avatar URL for the Discord bot. If set, the bot will attempt to change its avatar.
        /// </summary>
        public string? DiscordBotAvatar { get; set; }

        // Search settings
        /// <summary>
        /// Stop monitoring an edition once it has been imported and has a file.
        /// </summary>
        /// <remarks>
        /// A monitored edition is searched every six hours whether or not it is wanted, so a
        /// finished library keeps querying indexers forever in the hope of an upgrade. That is the
        /// *arr default and it is defensible on a private tracker; against a site that bans for
        /// volume it is the whole bill. On by default: a downloaded book is done, and upgrade
        /// searching is opt-in per edition anyway. Turn it off to keep imported books monitored.
        /// </remarks>
        public bool UnmonitorImportedEditions { get; set; } = true;

        public bool PauseAutomaticSearch { get; set; }

        /// <summary>
        /// Enable searching Amazon as part of intelligent searches.
        /// </summary>
        public bool EnableAmazonSearch { get; set; } = true;

        /// <summary>
        /// Enable searching Audible as part of intelligent searches.
        /// </summary>
        public bool EnableAudibleSearch { get; set; } = true;

        /// <summary>
        /// Enable using OpenLibrary augmentation during intelligent searches.
        /// </summary>
        public bool EnableOpenLibrarySearch { get; set; } = true;

        /// <summary>
        /// Preferred default Audible/Audible market region for Add New searches.
        /// </summary>
        public string DefaultSearchRegion { get; set; } = "us";

        /// <summary>
        /// Preferred default language filter for Add New searches.
        /// </summary>
        public string DefaultSearchLanguage { get; set; } = "english";
    }
}
