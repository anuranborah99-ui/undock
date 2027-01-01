# Undock

Keeps a separate, fixed setup for your laptop on its own and for each monitor you connect, and stops the laptop running in a bag.

![The Undock window, with example screens](docs/window.png)

*The screens in this picture are examples.*

## Start
1. Download the zip from [Releases](../../releases/latest), unzip it and run `Undock.exe`. It copies itself to your programs folder, adds a Start menu entry and starts with Windows.
2. Windows may say "Windows protected your PC" because the app is not signed. Choose More info, then Run anyway.
3. Arrange the laptop the way you like with no monitor connected and press **Save this setup**.
4. Connect the monitor, arrange that, and press **Save this setup** again. Do it once more with the lid closed if you use it that way.

## What a setup holds
Which screens are on, position, resolution, aspect ratio handling, refresh rate, rotation, scaling, HDR, desktop icon positions and size, wallpaper, and taskbar hiding.

## Lid
- Monitor connected: closing the lid does nothing, plugged in or on battery.
- No monitor: closing the lid hibernates.
- Monitor unplugged while the lid is shut: hibernates after 20 seconds.
- If Undock crashes, a small helper puts the safe lid setting back. Quitting does the same.

## Status
New. The logic is tested on a simulated laptop. Restoring icons, wallpaper and resolution, and hibernating, still need checking on real hardware. Test the lid yourself before you rely on it in a bag.

## Build
`dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o out`

Tests: `dotnet test tests`. `Undock.exe --check` writes what the app can see to `undock-check.txt` on the desktop and changes nothing.
