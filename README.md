# ScreenDriver

A .NET 11 driver for the QinHeng Electronics UsbMonitor 3.5" (Revision A protocol) on Linux. Sends graphics to a 320x480 USB screen over serial, targeting IoT-style system monitoring displays, and runs as a KDE Plasma tray app.

## Features

- System monitoring widgets: CPU, GPU, memory, disk, network, clock, date, and background
- Three built-in themes — `band-maid` and `static` (landscape), `eva` (portrait) — hot-swapped without reconnecting the device
- KDE Plasma tray icon showing connected, off or disconnected
  - Menu: screen on/off, brightness presets, orientation, theme switching, quit
  - Scroll over the icon to adjust brightness in 5% steps; middle-click toggles the screen
  - Notifications when the screen connects or disconnects; auto-reconnects when replugged
- Starts without the screen and connects when it appears; brightness and on/off are restored after a reconnect
- Remembers brightness, orientation and theme between runs in `$XDG_STATE_HOME/screendriver/state.json` (default `~/.local/state/`); the screen always starts on
- Logs to stdout; Quit, Ctrl+C, SIGTERM or closing the terminal turns the screen off and exits
- Single instance per user (lock file in `$XDG_RUNTIME_DIR`)

## Hardware

- **Screen:** QinHeng Electronics UsbMonitor 3.5" (320x480, RGB565 LE)
- **Protocol:** Revision A — 6-byte command packets over serial at 115200 baud, RTS/CTS flow control
- **Device node:** `/dev/ttyACM0`

## Prerequisites

- .NET 11 SDK
- KDE Plasma session for the tray icon (StatusNotifierItem over the D-Bus session bus). Without one, the app logs the error and keeps driving the screen; quit with Ctrl+C.

### Linux serial port access

The screen appears as a serial device (`/dev/ttyACM0`). By default, only `root` can access it. To avoid running with `sudo`, add your user to the `dialout` group:

```bash
sudo usermod -aG dialout $USER
```

Then **log out and back in** (or reboot) for the change to take effect. Verify with:

```bash
groups
# Should include "dialout" in the output
```

This grants your user access to all serial devices on the system (`/dev/ttyACM*`, `/dev/ttyUSB*`, etc.).

## Build and run

```bash
# Build
dotnet build

# Run (waits in the tray until the screen is connected)
dotnet run --project src/ScreenDriver

# Run with a specific port
dotnet run --project src/ScreenDriver -- /dev/ttyACM1

# Print the version and exit
dotnet run --project src/ScreenDriver -- --version

# Test
dotnet test

# Publish self-contained single-file binary
dotnet publish src/ScreenDriver -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true -o ./publish

# Run the published binary
./publish/ScreenDriver
```

## Install

To install as `screenctl` and run from anywhere:

```bash
chmod +x install.sh
./install.sh
```

This publishes a self-contained binary and installs:

| What | Where |
|---|---|
| Binary, native libraries, `themes/`, `icons/` | `~/.local/share/screenctl/` |
| `screenctl` symlink | `~/.local/bin/` |
| Launcher entry (app menu, KRunner) | `~/.local/share/applications/screenctl.desktop` |

Then run `screenctl` from a terminal (logs to stdout), or launch **ScreenDriver** from the application menu. There is no autostart. To start it at login, add the launcher entry under System Settings → Autostart. Re-run `./install.sh` to upgrade; restart a running instance afterwards.

## Project Structure

```
src/ScreenDriver/
├── Controller/   — Orchestration (screen controller, widget scheduler, commands, events)
├── Device/       — Hardware layer (serial connection, device scanner, protocol encoding)
├── Rendering/    — SkiaSharp helpers (RGB565 frame conversion, backgrounds)
├── Themes/       — Theme definitions and registry
├── Tray/         — Tray UI on TrayKit (presenter, menu/tooltip content, brightness scroll)
├── Widgets/      — Domain widgets (CPU, GPU, memory, disk, network, clock, date, text)
├── ConsoleLog.cs
└── Program.cs
src/TrayKit/      — KDE tray library (StatusNotifierItem, dbusmenu, notifications over D-Bus)
tests/            — xUnit v3 tests (ScreenDriver.Tests, TrayKit.Tests)
themes/           — Theme assets (images, fonts), copied to the build output
```

## Documentation

- [`docs/revision-a-protocol.md`](docs/revision-a-protocol.md) — Full protocol reference (commands, byte layout, image transfer)
- [`docs/usb-screen-discovery.md`](docs/usb-screen-discovery.md) — How to identify the screen on Linux
- [`docs/bitwise-encoding-guide.md`](docs/bitwise-encoding-guide.md) — Visual guide to the bitwise encoding used in the protocol
- [`docs/system-stats.md`](docs/system-stats.md) — How live system metrics are collected and calculated
- [`docs/widget-scheduling.md`](docs/widget-scheduling.md) — How widgets are timed and aligned to interval boundaries

## Acknowledgments

This project's protocol implementation is based on the reverse-engineering work done by [turing-smart-screen-python](https://github.com/mathoudebine/turing-smart-screen-python). Their project decoded the USB screen communication protocol that made this .NET driver possible.

## AI-assisted development

This project is developed with AI assistance using [Claude Code](https://claude.com/claude-code). Code, documentation, and architecture decisions are human-reviewed and directed.

## License

[MIT](LICENSE)
