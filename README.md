# Ripple

A lightweight, local-first Twitch chatbot for Windows, created by **Amorathecat** with substantial AI-assisted development. Designed from a streamer's perspective: quick setup, native sound playback, and a browser dashboard without bundling a browser.

**Current preview: v0.5.3** · Windows x64 · [Roadmap](ROADMAP.md) · [Changelog](CHANGELOG.md) · [Setup and upgrade guide](docs/START-HERE.txt)

## Features

- Native MP3/WAV sound effects triggered by Twitch chat, with bulk import, editable commands, inline previews, permissions, cooldowns and random folders.
- Playback policies: interrupt, queue, ignore or overlap; skip, stop, mute and clear queue.
- Selectable Windows audio outputs for routing to Voicemeeter or other devices.
- Custom chat messages and commands with variables, aliases, preview and built-in offline documentation.
- Built-in `!sounds`, `!sfx` and `!commands` discovery lists.
- Viewer introductions with a sound, message or both, once per live stream.
- Edit stream title and game/category from chat or the dashboard.
- Twitch EventSub chat, Helix replies and built-in Twitch sign-in; no developer registration for ordinary users.
- Existing Channel Point reward mappings to sounds or local OBS video clips, including random folders.
- Optional authenticated, playback-only LAN controls.
- Tray controls, optional automatic startup and reconnection, and a local browser dashboard.

No bundled Chromium, mandatory cloud service or telemetry. Twitch and OBS integrations communicate with those services when configured.

## Download and run

Visit [Releases](https://github.com/amorathecat1/Ripple/releases) for published Windows ZIPs when available. Extract the ZIP and run Ripple.exe. Open http://127.0.0.1:8750/ if the dashboard doesn't open automatically. Click **Connect with Twitch** and approve the requested permissions. Configure automatic connection in Settings if desired.

Ripple.exe is currently unsigned. This is preview software; keep backups and review the setup guide before upgrading. Sound and video files remain on your own drive. Local settings and credentials are stored separately under `%LOCALAPPDATA%\RippleBot`; don't share that folder. Never expose the admin dashboard to the internet.

## Performance

Reported by the creator on a Ryzen 5 2600 Windows PC, not a universal benchmark:

| Build | Observed RAM | Observed CPU |
| --- | --- | --- |
| v0.1–0.3 | Around 90–97 MB with 45 sounds | 0% idle, 0.1–0.3% playback |
| v0.4 | 63.7–64 MB after restart; 71–73 MB queued playback | 0.1–0.3% playback |
| v0.5.1 | 68.2 MB idle | Not measured |
| v0.5.2 | 68.7 MB during OBS video redemption | 0% reported while Ripple was idle |

OBS decodes and renders redeemed video; its own resource usage isn't included in Ripple's measurements.

## Build from source

Requires the .NET 10 SDK and NuGet access.

```powershell
dotnet run --project checks/checks.csproj
dotnet publish Ripple/Ripple.csproj -c Release -r win-x64 --self-contained true
```

The application is in `Ripple/bin/Release/net10.0-windows/win-x64/publish/`. The C# checks compile the same production logic and use simulated Twitch and OBS responses and don't replace live Windows integration testing. See [checks/README.txt](checks/README.txt).

## License

Ripple is licensed under the [GNU General Public License v3.0 only](LICENSE). Third-party NAudio is distributed under its own [MIT license](licenses/NAudio-LICENSE.txt). This is an independent project, not affiliated with Twitch, OBS, Streamlabs or StreamElements.

Feedback is welcome; there is no promise of a support schedule or future releases.
