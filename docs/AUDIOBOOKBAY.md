# AudioBook Bay

Bookmarkarr uses an existing AudioBook Bay indexer through Prowlarr. Stock Prowlarr
does not include it in the supported indexer catalog. Treat AudioBook Bay as an
optional source and keep Usenet or other configured sources available while it
is paused.

## Install in Prowlarr

1. In Bookmarkarr, open **Settings → ABB Patch** and download the definition.
   One page is the default. The custom definition carries the post language
   and supports a longer result list when deliberately configured.
2. Save the definition as
   `Definitions/Custom/audiobookbay-custom.yml` inside Prowlarr's config directory.
   The custom filename is distinct from the legacy `audiobookbay.yml`.
3. Load and add the custom Cardigann entry in Prowlarr. Keep one ABB entry
   enabled. Prowlarr can contact the site when testing or adding an indexer,
   so do that only when ABB is available and its cooldown has expired.
4. Save the Prowlarr connection in Bookmarkarr. Use **Connect existing indexer**
   to repoint an existing compiled entry, or import the custom one from
   **Settings → Indexers**. Connect a torrent-capable download client for magnets.

The default Bookmarkarr Compose file leaves Prowlarr's configuration on its
own volume. Existing installations can continue running the legacy definition.
Changing its filename in Prowlarr requires updating the saved definition
reference as well. Back up Prowlarr before making that change, and verify
the new entry via the local status API. A newer stock Prowlarr image does
not guarantee ABB compatibility.

## Request limits and refusals

Bookmarkarr shares one rolling hourly budget and a persisted cooldown across
recognized ABB entries. Sixty estimated requests per hour is the default and
ceiling, with 20 percent held back for interactive use. A lower configured cap
wins across entries. Requests spend a page per search page, and a release
detail HTTP request spends one slot per hop. Unknown legacy page counts are
charged at the legacy three-page default. A request whose full cost does not fit
stays local. The downloadable definition defaults to one page with a
12-second request delay between pages. These are local settings, and the site
may require substantially less traffic.

Search results, test searches, and release-detail fetches share the pause.
For the routine Indexers connection test Bookmarkarr requests capabilities.
**Run search test** in the ABB tab requires an explicit title, submits one
query through the search budget, and reports a refusal separately from a
genuinely empty feed. A valid empty Torznab feed from a recognized Prowlarr
connection is checked against Prowlarr's local indexer status.

A 429, 403, refusal-shaped response, or invalid ABB feed stops further requests
during an escalating cooldown. Both forms of `Retry-After` are honored when
the indicated wait is longer. Avoid testing from other clients during that wait.
In Prowlarr, use query and grab limits as an additional backstop for requests
made outside Bookmarkarr. Prowlarr counts queries and grabs, so remember that
a query can include several page requests.

Automatic edition search starts with Usenet and skips ABB for ebooks. The
edition's download-client category is used only for submission. Torznab uses
the numeric categories configured on the indexer.
