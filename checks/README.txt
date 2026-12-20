Run dotnet run --project checks/checks.csproj -c Release from the source root.
The checks link production logic directly, and simulate Twitch and OBS responses.
They do not exercise actual Windows audio, live Twitch, LAN, or OBS playback.
Optional dashboard test uses Python Playwright and BROWSER_BIN; Ripple does not ship or require Chromium.
