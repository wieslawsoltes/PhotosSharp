# PhotosSharp Implementation Plan

## Phase 0 – Bootstrap
- Initialize solution: `PhotosSharp.sln`, projects `PhotosSharp.Core`, `PhotosSharp.Avalonia`, shared `Directory.Build.props`, test projects.
- Configure analyzers, nullable, warnings-as-errors; add CI skeleton (GitHub Actions) to build and test on Win/macOS/Linux.

## Phase 1 – Authentication Layer
- Implement HTTP plumbing with cookie container, default headers, logging/redaction.
- Implement Apple ID auth client: username/password login, 2FA challenge submit, trust-device request, session discovery (setup endpoint).
- Add secure credential/trust storage abstractions and platform implementations.
- Integration tests against mocked responses; manual validation checklist for real accounts (not in CI).

## Phase 2 – Core Photos API Wrapper
- Implement models for albums/assets/resources; JSON serialization and normalization helpers.
- Implement Photos service client: list albums, list assets (with paging/filters), fetch album contents, fetch asset details, obtain sync tokens/cursors.
- Add error mapping (401/403/429/5xx) and retry/backoff policies.
- Tests with recorded fixtures for pagination and delta sync.

## Phase 3 – Caching and Storage
- Add SQLite metadata store with migrations (albums, assets, sync tokens, etags); repository interfaces.
- Add blob cache (content-addressed) with LRU eviction; configurable limits.
- Implement thumbnail handling (service-derived and local generation via SkiaSharp); checksum verification.
- Tests covering cache hits/misses, eviction, corruption recovery.

## Phase 4 – Media Download Service
- Implement download manager with chunked downloads, resume support, checksum verification, progress events, cancellation tokens.
- Support selection of media variants (original vs derivative).
- Backpressure controls and concurrent download limits.
- Tests with mock server for partial downloads and failure recovery.

## Phase 5 – Avalonia Viewer
- MVVM scaffolding, navigation, theming; dependency injection setup.
- Sign-in flow UI (credentials, 2FA prompt, trust toggle) wired to auth service; error/display states.
- Albums grid with virtualized covers and counts; filtering/search.
- Photos grid with virtualization and lazy thumbnail loading; status badges for cached/downloading.
- Detail view with zoom, video playback, metadata panel, download button.
- Settings page: cache size controls, clear cache, log viewer, diagnostics (last sync, session age).
- Offline behavior: use cached metadata and media; queue downloads until online.
- UI smoke tests (headless) for navigation and bindings.

## Phase 6 – Sync and Background Tasks
- Implement initial full sync pipeline (metadata + thumbnails), then incremental sync using tokens.
- Add refresh controls and auto-refresh schedule with jitter; propagate progress to UI.
- Graceful error handling and recovery paths (reauth prompts, retry messages).

## Phase 7 – Telemetry, Logging, and Diagnostics
- Structured logging with correlation ids; redact secrets.
- Optional local telemetry (counts, cache hit rate, throughput); toggle in settings.
- Diagnostics panel and exportable logs for support.

## Phase 8 – Hardening and Packaging
- Performance tuning for large libraries (DB indices, parallelization tuning, virtualization perf).
- Finalize CI: code coverage thresholds, binary publishing for Win/macOS/Linux (runtime-specific).
- Prepare release notes, known limitations, ToS/usage guidance, and security documentation.

## Phase 9 – Acceptance and Handoff
- Manual test passes across target OSes with real accounts.
- Verify offline/online transitions, large album pagination, and long-running download stability.
- Tag v0.1.0, publish artifacts, and open backlog for uploads/shared-album features.
