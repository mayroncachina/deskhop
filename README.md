<p align="center">
  <img src="assets/deskhop.svg" width="128" alt="Deskhop logo">
</p>

<h1 align="center">Deskhop</h1>

<p align="center">
  Tiny monitors on your Windows 11 taskbar, one per virtual desktop.<br>
  Click to hop, hover to see what's open, drag a window onto a monitor to send it there.
</p>

<p align="center">
  <a href="https://github.com/mayroncachina/deskhop/releases/latest"><img src="https://img.shields.io/github/v/release/mayroncachina/deskhop?sort=semver" alt="Latest release"></a>
  <a href="https://github.com/mayroncachina/deskhop/releases"><img src="https://img.shields.io/github/downloads/mayroncachina/deskhop/total" alt="Downloads"></a>
  <img src="https://img.shields.io/badge/Windows-11-0078D4" alt="Windows 11">
  <img src="https://img.shields.io/badge/.NET_Framework-4.x-512BD4?logo=dotnet&logoColor=white" alt=".NET Framework 4.x">
  <a href="LICENSE"><img src="https://img.shields.io/github/license/mayroncachina/deskhop" alt="License: Apache 2.0"></a>
</p>

<p align="center">
  <img src="docs/demo.gif" alt="Animation: hovering a monitor shows the apps on that desktop, clicking it switches desktops, a window is dragged onto monitor 3, and Alt+3 jumps there">
</p>

## What you see

Each virtual desktop gets a small monitor next to the clock. Its screen tells you the state at a glance:

| Screen | Meaning |
|---|---|
| Lit in your accent color | The desktop you're on |
| Lit gray | Has open windows |
| Dark, outline only | Empty |
| Dashed, with **+** | Creates a new desktop |

If you've named a desktop in Task View, the monitor shows its name instead of the number.

## What you can do

- **Click** a monitor to go to that desktop.
- **Hover** a monitor to see the apps open on it, with their icons. Apps with several windows get a count badge.
- **Drag a window** by its title bar and drop it on a monitor to move it to that desktop. The window keeps its size and position, and you stay where you are.
- **Scroll** over the bar to go to the next or previous desktop.
- Press **Alt + 1** to **Alt + 9** to jump straight to a desktop.
- **Drag the bar** to put it anywhere. It remembers the spot.
- **Right-click** for: new desktop, close current desktop, start with Windows, reset position, about, quit.

Deskhop follows your Windows theme (light or dark) and accent color, hides itself while an app is full screen, and shows its text in Portuguese or English depending on your Windows language.

## Install

1. Download `Deskhop.exe` from [Releases](../../releases).
2. Put it in a folder of its own, for example `C:\Users\<you>\Deskhop`, and run it.
3. Right-click the bar and choose **Start with Windows** if you want it at every login.

It's a single executable of under 100 KB. No installer, no service, no dependencies beyond the .NET Framework 4.x that ships with Windows.

Windows SmartScreen may warn about an unsigned app the first time. Choose **More info → Run anyway**, or build it yourself (below).

## Build from source

Windows already includes the C# compiler Deskhop needs, so there's nothing to install:

```powershell
.\build.ps1
```

The result is `dist\Deskhop.exe`.

Two scripts regenerate committed assets; you only need them when you change what they draw:

- `tools\make-icon.ps1` builds the app icon and logo PNG from `assets\deskhop.svg`.
- `tools\make-demo.ps1` renders `docs\demo.gif`, the animation above. It compiles the app's own drawing code, so the animation matches the real look.

## Requirements

- Windows 11. Moving windows by drag and drop needs 24H2 or later (see below).
- Windows 10 isn't tested.

## How it works

- **Switching to the next or previous desktop** sends the same `Win + Ctrl + ←/→` shortcut you'd press yourself, so it uses Windows' own animation.
- **Jumping further** goes straight to the desktop you picked, without passing through the ones in between. It uses the same internal interface as moving windows (below); if a Windows update breaks it, Deskhop falls back to the shortcut, one desktop at a time.
- **Desktop list, names and the current desktop** are read from Explorer's registry keys under `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops`.
- **Which windows live on which desktop** comes from the documented `IVirtualDesktopManager` API.
- **Moving another program's window** has no public API on Windows. Deskhop uses Explorer's internal `IVirtualDesktopManagerInternal` interface, which Microsoft changes between major Windows releases. If a Windows update breaks it, Deskhop tells you it couldn't move the window, and everything else keeps working.
- **The bar** is a layered window drawn with per-pixel transparency, so the monitors sit directly on the taskbar like native icons.

## Uninstall

Right-click the bar, untick **Start with Windows**, choose **Quit**, and delete the folder with `Deskhop.exe`.

## Notes

Not related to the [DeskHop KVM switch](https://github.com/hrvach/deskhop) by hrvach, a hardware device for sharing a keyboard and mouse between computers.

## License

[Apache License 2.0](LICENSE)
