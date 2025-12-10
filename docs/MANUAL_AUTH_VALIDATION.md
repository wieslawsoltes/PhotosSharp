# Manual Authentication Validation Checklist

- Pre-req: Apple ID with iCloud Photos enabled; ensure a trusted device is available to receive 2FA codes.
- Build: `dotnet build PhotosSharp.sln -c Release`; run viewer once to ensure dependencies restored.
- Sign-in happy path:
  - Start sign-in with valid Apple ID/password in viewer or a small console harness.
  - Expect HTTP 204/200 from sign-in; verify albums/metadata bootstrap request succeeds.
  - Confirm `AuthSession` snapshot saved to credential store (inspect file path or logs).
- Two-factor flow:
  - Trigger sign-in; expect 409 with `scnt` and `X-Apple-ID-Session-Id`.
  - Submit 2FA code; expect success plus subsequent trust-device call if enabled.
  - Confirm trust token present in session and persisted snapshot.
- Expiry handling:
  - Simulate expired session (delete cookies or set `ExpiresAt` in snapshot to past) and ensure re-auth is requested.
- Security checks:
  - Verify secrets/cookies never appear in logs.
  - Confirm credential store location is user-local and encrypted (if protector configured).
- Offline/edge:
  - Attempt sign-in with network disabled; ensure clear error surfaced without crash.
  - Attempt invalid 2FA code; expect retry with informative message and without persisting session.
