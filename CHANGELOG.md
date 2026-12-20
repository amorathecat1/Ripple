# Changelog

All versions are Windows x64 previews. Historical source snapshots are preserved as separate commits.

## v0.5.3 — 2026-12-20
- Maintenance: format C# without changing its syntax, retain historical version tags.
- Compile shared production source directly in cross-platform checks instead of duplicating files.
- Retry temporary Twitch HTTP failures with capped exponential backoff; report authorization failures.
- Cancel playback and network sessions on tray exit; attempt OBS stop using the original source and connection.
- Avoid overlapping periodic dashboard refresh requests; enable NuGet vulnerability auditing.
- Updated Windows Actions workflow. No new runtime dependency or interface feature.
- Windows live Twitch/OBS, shutdown and RAM/CPU regression testing is pending.

## v0.5.2 — 2026-12-20
- OBS WebSocket JSON subprotocol negotiation, explicit authentication/close diagnostics and media source validation.
- User confirmed OBS video reward playback works after correcting the copied OBS password. Observed 68.7 MB RAM and 0% reported CPU while Ripple was idle.

## v0.5.1 — 2026-12-20
- Built-in public Twitch application ID and browser-based device authorization.
- Automatic signed-in channel detection and one-time login migration.
- User reported 68.2 MB idle RAM.

## v0.5 — 2026-12-20
- EventSub WebSocket chat and Helix replies replace IRC.
- Built-in sound and command discovery lists.
- Twitch Channel Point reward mappings to local sounds or OBS videos.
- Optional playback-only LAN dashboard.
- EXE/tray icon; unused WPF runtime removed.

## v0.4 — 2026-12-20
- Startup and reconnect settings; device routing; sound queues and playback policies.
- Viewer introductions and title/game controls via chat and dashboard.
- Helix and EventSub stream status with IRC chat.
- User verified sound queue, skip and title/category changes.

## v0.3 — 2026-12-19
- Random sound folders, optional recursive selection and repeat prevention.
- Sound aliases and bulk edit/removal.

## v0.2 — 2026-12-19
- Inline bulk sound import and command-name editing.
- Command response variables, preview and documentation.

## v0.1 — 2026-12-19
- Initial local Windows dashboard, tray application, Twitch chat, custom commands and native sound playback.
