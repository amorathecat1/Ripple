# Ripple development roadmap
Updated December 20, 2026

## Working baseline • v0.3
- v0.1 introduced the standalone Windows tray app, local dashboard, Twitch chat, saved commands and native SFX.
- v0.2 added bulk import with inline edits, live response previews, variables and offline documentation.
- v0.3 added random folders, optional subfolders, repeat prevention, sound aliases and bulk editing and removal. Keep this build available for rollback.

## v0.4 Windows preview • implemented December 20, 2026

The release includes startup settings, WASAPI routing, playback policies, viewer intros, stream controls, Helix and EventSub stream monitoring. IRC remains the chat transport. New channel edits require separate broadcaster consent. No music service or embedded browser was added.

### Verification
- Passed the .NET release build and automated checks for legacy settings, command permissions, simulated Twitch updates and failures, queue policies, intro history after restart and the next broadcast. Browser workflows passed against simulated data.
- Executable size grew from 75,509,498 to 75,773,361 bytes, under the 100 MB target.
- Pending Windows and Twitch checks include startup, device routing, sound timing, consent, live stream transitions and CPU/RAM comparison. Keep v0.3 for rollback.

### Scope delivered
- General settings. Offer Windows startup, silent launch, dashboard on launch and automatic Twitch connection. Preserve tray access and existing launch behavior by default.
- Stream title and game/category controls. Show current values together in the browser dashboard with an editable title, searchable Twitch category picker and one Save button. Allow either field to change independently.
- Chat commands. `!title` and `!game` show current values. With arguments, update the corresponding field. Default edits to broadcaster only with optional moderator access. Suggest matches for ambiguous categories without changing the current game.
- Use Twitch Helix with broadcaster authorization (`channel:manage:broadcast`). Support separate bot logins. Confirm successful changes, refresh the dashboard and report errors. Test both entry points and document permissions.
- Audio. Let users select, test and save Windows outputs for Voicemeeter Potato. Allow intros to share the SFX device or use a separate one. Warn on missing devices. Make fallback optional.
- Playback. Keep Interrupt as default. Offer Queue, Ignore and Overlap with queue length, spacing, duplicate handling, concurrency limits, skip and clear.
- Viewer intros. Trigger on a configured viewer’s first qualifying message during a live broadcast. Support message, sound or both, random folders, volume, enable switches and local preview. Ignore self-generated messages. Consider ignoring commands, randomized greetings and spacing between arrivals.
- Persist intro history by Twitch stream ID across restarts. Reset automatically on a new broadcast. Skip manual reset. Test a restart midstream and the next broadcast.
- Keep working IRC chat initially. Use Helix for identifying the current stream and EventSub for online/offline events. Evaluate chat migration separately.
- Update the offline guide and test upgrades with existing settings and Twitch authentication.

## Later ideas • tentative order
1. Twitch Channel Point video redemptions with an OBS browser source, local clips, random folders, playback controls and queue.
2. Authenticated phone and modern iPad remote for approved actions. Keep admin controls local. Exclude the original iPad Mini.
3. Original 15-key Stream Deck integration using the same actions. Explore dynamic button states.

## Decisions and constraints
- Keep Ripple lightweight and local. No bundled Chromium, telemetry or mandatory Docker. Keep optional integrations idle until enabled.
- Earlier Windows measurements with up to 45 sounds were about 90–97 MB RAM, 0% reported idle CPU and 0.1–0.3% during playback. Recheck each release. Tentative targets are under 125 MB idle RAM, 0.5% idle CPU and 100 MB executable size.
- Preserve quick inline workflows, back up settings before upgrades and leave original media untouched.
- Song requests via !sr and YTProxy are shelved. A shared playlist link is sufficient. Music stays on its own Voicemeeter channel.
- Leave standard alerts and overlays to StreamElements. No viewer timezone tracking or automatic recursive scanning in the regular importer.
