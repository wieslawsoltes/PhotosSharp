# PhotosSharp iCloud Library and Avalonia Viewer – Technical Specification

## Feasibility Assessment
- Apple does not publish an official public API for iCloud Photos; however, the iCloud Web endpoints used by icloud.com can be accessed with standard HTTP clients, session cookies, and trust tokens. Community tools (e.g., icloudpd, pyicloud) demonstrate the approach and confirm practical feasibility.
- Requirements: Apple ID credentials, 2FA/2SV support, device-specific `X-APPLE-WEBAUTH-TOKEN` (trust) cookie, and per-session service tokens (`X-APPLE-WEB-KB` etc.). All communication is HTTPS-based; no reverse-engineered binary protocols are needed.
- Legal/compliance: use only with the user’s own account; do not ship credentials or bypass 2FA. The project should document that Apple may change endpoints at any time.

## Goals
- C#/.NET library (`PhotosSharp.Core`) that authenticates to iCloud Photos, enumerates albums, assets, metadata, and downloads media (original or derivatives) with caching.
- Cross-platform Avalonia UI (`PhotosSharp.Avalonia`) that signs in via web-like flow, shows albums and photos, downloads on demand, and supports offline browsing of cached items.
- Provide a stable API surface suitable for headless sync tools and the UI; keep Apple-specific details behind interfaces.

## Non-Goals
- Building a full backup tool with conflict resolution.
- Editing photos, uploading media, or managing shared albums (initial release focuses on read-only library plus local caching).
- Providing command-line tooling (can be added later).

## Target Platforms
- .NET 8, C# 12.
- Avalonia 11 targeting Windows/macOS/Linux (x64/arm64 where supported).

## Solution Layout
- `src/PhotosSharp.Core` (library)
  - `Auth` – Apple ID auth, session cookies, trust token handling.
  - `Http` – typed HTTP clients, retry/backoff, rate limiting.
  - `Models` – POCO/record models for accounts, albums, assets, resources.
  - `Services` – album/asset queries, media download, metadata normalization, caching.
  - `Storage` – cache persistence (SQLite for metadata, filesystem for blobs).
  - `Abstractions` – interfaces for mocking (IAuthClient, IPhotosService, ICacheStore).
- `src/PhotosSharp.Avalonia` (viewer)
  - MVVM with `CommunityToolkit.Mvvm` or `ReactiveUI`.
  - Views: Sign-in, Albums grid, Photos grid, Photo detail, Settings/Diagnostics.
  - Services: theme manager, navigation, dialogs, telemetry toggle.
- `tests/PhotosSharp.Core.Tests`, `tests/PhotosSharp.Avalonia.Tests` (unit + integration; UI smoke via headless).

## Authentication and Session Management
- Flow:
  1) Username/password POST to Apple ID auth endpoint to start session; parse session cookies and temporary session token.
  2) Handle 2FA challenge: trigger code delivery, submit verification code, obtain trusted-session cookies.
  3) Optionally request “trust this device” to receive long-lived trust token; store in secure platform keychain (DPAPI/Keychain/KWallet).
  4) Use session cookies to call iCloud setup endpoint, discover service URLs (Photos service base URL).
  5) Maintain cookie jar per account; refresh before expiry, persist to disk encrypted.
- Security:
  - Store passwords only in memory; encourage token reuse with trust cookie.
  - Persist trust/refresh cookies encrypted; never log secrets.
  - Pluggable `ICredentialStore` with default OS-specific secure storage.

## Photos API Interaction
- Base: use discovered Photos service URL (from setup response) plus endpoints for `albums`, `assets`, `assets/details`, and `assets/download`.
- Requests: JSON over HTTPS with auth cookies and session headers; ETags for cache validation where available.
- Pagination and delta:
  - Support cursor-based pagination.
  - Use sync tokens where available to request incremental changes; otherwise, fall back to timestamp diffs.
- Media:
  - Download original or specific derivatives (e.g., 2048px JPEG, video HLS/MP4 variants) based on requested `MediaFormat`.
  - Support chunked downloads with resume and checksum verification (SHA-1/MD5 provided by service when available).

## Data Model (Core)
- `AccountSession`: account id, dsid, session cookies, trust token metadata, expiry.
- `Album`: id, name, type (smart/regular/shared), item count, cover asset id, timestamps.
- `Asset`: id, album ids, media type (image/video/live), dimensions, creation time, master record version, flags (favorite, hidden, burst).
- `MediaResource`: derivative id, type, size bytes, width/height, checksum/hash hints, url.
- `LocalAsset`: extends `Asset` with local cache status, file paths, hashes.

## Services (Core)
- `IAuthService`: login, refresh, trust device, revoke.
- `IPhotosService`: list albums, list assets (filters, paging), get asset metadata, get album contents, get changes since token.
- `IMediaDownloadService`: fetch media resources, manage partial downloads, verify checksums, emit progress.
- `ICacheStore`:
  - Metadata store: SQLite with migrations (`Microsoft.Data.Sqlite`), storing albums/assets, sync tokens, etags, and mapping to local files.
  - Blob store: content-addressed by hash; path schema `cache/{accountId}/{assetId}/{variant}.ext`.
  - Eviction policy: size-based LRU; configurable max size.
- `INormalizationService`: normalize asset metadata to library models (handling region/timezone quirks).
- `ILoggingService`: hook to `ILogger` (Microsoft.Extensions.Logging); redacts headers/cookies.

## Avalonia Viewer UX
- Sign-in screen: Apple ID + password, 2FA prompt, “Trust this device” toggle. Progress and error states.
- Albums view: responsive grid, cover thumbnails, item counts, search/filter.
- Photos view: virtualized grid, lazy thumbnail loading from cache/remote, status badges (downloading, cached).
- Detail view: zoomable image, video playback, basic metadata panel (date, device, album links), download original button.
- Settings: cache size controls, clear cache, choose download folder, theme, logs viewer, diagnostic ping to iCloud.
- Offline behavior: show cached items and metadata; queue downloads until online.
- Accessibility: keyboard navigation, focus cues, color-contrast aware themes.

## Caching and Sync
- On first login: full metadata sync to SQLite; download album covers and small thumbnails.
- Incremental sync: poll or manual refresh using sync tokens; update changed assets/albums; prune missing items.
- Thumbnails: derive from downloaded media via SkiaSharp or request service-provided derivatives; store alongside metadata.
- Conflict handling: prefer server truth; local cache is disposable.

## Error Handling and Resilience
- Centralized HTTP error mapping (401 => reauth; 429 => backoff; 5xx => retries with jitter).
- Retry policy with exponential backoff and max attempts; circuit breaker for repeated failures.
- Safe cancellation tokens for long-running downloads; resumable partial files.
- Surface actionable errors to UI with recovery hints.

## Logging, Telemetry, and Diagnostics
- Structured logging with correlation ids per request.
- Optional local-only telemetry: request counts, cache hits, download throughput.
- Diagnostics panel in UI: last sync time, errors, session age.

## Testing Strategy
- Unit tests: model parsing, cache operations, retry policies, download chunking logic.
- Integration tests (mock server): replay captured fixtures of iCloud responses; no real credentials in CI.
- UI tests: Avalonia headless smoke (navigation, basic bindings).
- Manual checklist: auth with 2FA, large library pagination, offline mode, cache eviction.

## Build, Packaging, and Tooling
- .NET 8 SDK; `Directory.Build.props` to share analyzers (`Microsoft.CodeAnalysis.NetAnalyzers`, nullable enabled, treat warnings as errors).
- CI: build + tests on Windows/macOS/Linux; publish Avalonia single-file runtime-specific bundles; code coverage threshold.
- Optional signing/notarization steps for macOS/Windows if distributing binaries.

## Risks and Mitigations
- Apple may change undocumented endpoints: wrap all calls behind adapters with graceful error surfacing; include versioned API layer.
- 2FA flow differences per region/device: keep auth prompts flexible; allow manual cookie import as fallback.
- Large libraries (100k+ assets): rely on pagination, streamed downloads, virtualized UI, and sqlite indices.
- Legal/ToS changes: document usage boundaries; keep feature flags to disable functionality if required.
