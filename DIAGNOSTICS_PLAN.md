# Diagnostics & Error-Handling Follow-ups

- **Session expiry propagation**: Raise `SessionExpired` on 401/403 from HTTP clients; ensure UI navigates to sign-in and prompts reauth.
- **Auto-refresh lifecycle**: Dispose/await `AlbumsViewModel` auto-refresh loop when navigation leaves the view; avoid background tasks running indefinitely.
- **Sync progress accuracy**: Report incremental progress during album/asset paging and thumbnail downloads; use incremental sync when tokens exist.
- **Thumbnail selection safety**: Prefer explicit thumbnail/preview resources; avoid pulling originals for video/live assets.
- **Logging redaction**: Apply `Redactor` to any HTTP header logging; avoid emitting cookies/tokens.
- **Package alignment**: Align Microsoft.Extensions.* versions across projects to remove downgrade warnings.
- **Diagnostics export resilience**: Handle export path failures; allow user-specified target folder.
