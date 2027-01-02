# Changelog

## 1.4.1
- Security: a file named like a Windows library and placed next to Undock.exe, for example on the desktop, is no longer loaded into it.
- A published version is never replaced with different files, and GitHub signs a record of each build, so a download can be checked. See `SECURITY.md`.

## 1.4.0
- Opening an old Undock.exe no longer replaces a newer one. An old copy on the desktop is brought up to date.
- Switching takes about 2 seconds instead of 13.
- Rainmeter widgets land in the right place at any display scaling, and stay there after Rainmeter restarts.
- Sill, and widgets without a saved place, are pulled back when they hang over the edge of the screen.
- A note says Undock is running when Windows starts. It can open its window then too.

## 1.3.0
- One setup per monitor. Opening or closing the lid no longer makes a second one.
- Two setups saved by an older version for the same monitor are merged, and the one you saved last wins.
- Icons and widgets on the laptop's own screen keep their place there while the lid is shut.

## 1.2.0
- Rainmeter widgets go back to their place in each setup. So does Sill.
- Widgets that open after Undock, such as when Windows starts, are put in the right place too.
- Icons: an icon that did not land in the right place is no longer learned there, swapped icons no longer push each other aside, and two icons with the same name are told apart. Icons you move are remembered after about 10 seconds instead of a minute.
- Icons come back after a game changes the resolution.
- Power options: see and change Windows' own screen, sleep, hibernate and power button settings in Undock, with a description of each.
- After updating, put your widgets where you want them once in each setup and press Save this setup.

## 1.1.0
- Monitors are named by the size they report, for example 34" ultrawide, instead of the model name.
- Setups saved by 1.0 get the new names. Names you typed stay.

## 1.0.0
- Separate saved setups for the laptop alone and for each monitor.
- Stays on with the lid shut while a monitor is connected, hibernates when there is none.
