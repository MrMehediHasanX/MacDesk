# MacDesk

MacDesk is a lightweight, macOS-inspired desktop interface for Windows 11. It is built with C# and WPF on .NET Framework 4.8.

## What it includes

- A full-width status bar with the active app, Wi-Fi, sound, battery, date, and time.
- A dock based on Windows taskbar pins and running apps, with app icons and running/active indicators.
- DWM-powered window previews with controls to activate or close a window.
- Light and dark styling that follows the Windows app theme.

## Design goals

- Keep the interface compact, readable, and visually consistent.
- Use translucent surfaces without live blur and keep animations restrained.
- Prefer Windows events and native APIs to frequent polling or extra dependencies.
- Require no administrator access or automatic startup.

## Build and run

1. Use Windows 11 and install the .NET Framework 4.8 Developer Pack.
2. Open `MacDesk.csproj` in Visual Studio and build the **Release** configuration.
3. Run `bin\Release\MacDesk.exe`.

The HTML files in [`design`](design/) are the top-bar and dock visual references. The machine-specific `order.txt` fallback is intentionally not included in the public source.

> **Current behavior:** MacDesk hides the Windows taskbar while it is running and restores its previous state when it exits or recovers from an interrupted run.

MacDesk is an early-stage project; Windows integration and UI behavior may continue to evolve.
