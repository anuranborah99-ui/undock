<p><img src="docs/images/hero.webp" width="100%" alt="Undock, with a laptop connected to a 34-inch ultrawide"></p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/anuranborah99-ui/undock?style=flat-square&label=version&color=2ea371" alt="Latest version"></a>
  <img src="https://img.shields.io/badge/Windows-11-30363d?style=flat-square" alt="Windows 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-30363d?style=flat-square" alt="MIT licence"></a>
</p>

<p align="center">
  <b><a href="../../releases/latest/download/Undock-win-x64.zip">Download for Windows</a></b>
  &nbsp;·&nbsp; <a href="#install">Install</a>
  &nbsp;·&nbsp; <a href="#closing-the-lid">Lid</a>
  &nbsp;·&nbsp; <a href="#tested-and-not-tested">Testing</a>
  &nbsp;·&nbsp; <a href="CHANGELOG.md">Changelog</a>
</p>

Connecting a monitor usually moves the desktop icons and changes the scaling. Undock saves how everything looks with the laptop alone and with each monitor, and puts it back when you plug in or unplug.

It also controls what happens when you close the lid, so the laptop stays on at the desk and does not run hot in a bag.

## Setups

<p><img src="docs/images/setups.webp" width="100%" alt="The same window with only the laptop, and with a monitor connected"></p>

There is one setup for the laptop and one for each monitor. Each setup holds:

- **Screens:** which are on, position, resolution, aspect ratio, refresh rate, rotation, scaling and HDR
- **Desktop:** icon positions and size, wallpaper, and whether the taskbar hides
- **Widgets:** the position of Rainmeter widgets

If you move an icon or a widget later, the setup in use remembers it.

## Closing the lid

| Situation | What happens |
|---|---|
| Monitor connected | The laptop stays on, plugged in or on battery |
| No monitor | The laptop hibernates |
| Monitor unplugged while the lid is shut | The laptop hibernates after 20 seconds |
| Undock quits or crashes | The safe lid setting is put back |

You can choose sleep instead of hibernate.

## Power options

<p><img src="docs/images/power.webp" width="100%" alt="Power options for battery and plugged in"></p>

The Windows timers for the screen, sleep and hibernate are in the same window. Changing them here changes them in Windows.

## Install

1. Download the [zip](../../releases/latest/download/Undock-win-x64.zip), unzip it and run `Undock.exe`. It installs itself and starts with Windows.
2. With no monitor connected, arrange the desktop and press **Save this setup**.
3. Connect the monitor, arrange the desktop again and press **Save this setup**.

Windows may warn that the app is not signed. Choose **More info**, then **Run anyway**.

## Tested and not tested

Each build changes and restores icons, Rainmeter widgets, wallpaper, taskbar, resolution, scaling and the lid setting on a real Windows machine. That machine has one screen and no lid.

Switching between a laptop and a monitor, and hibernating with the lid shut, have only been tested in simulation. Test the lid yourself before you put the laptop in a bag.

## Build

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```
dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o out
dotnet test tests
```

The release build adds a few more options, listed in [build.yml](.github/workflows/build.yml). `Undock.exe --check` writes what the app can see to `undock-check.txt` on the desktop and changes nothing.

## Licence

[MIT](LICENSE). Undock is built with .NET, Avalonia, Skia and others: see [their licences](THIRD-PARTY-NOTICES.txt). The pictures are of the real app with example screens.
