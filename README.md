<div align="center">

# Keys & Mouse

**Keyboard and mouse input overlay for OBS.** Shows the keys you press, mouse clicks, scroll and mouse movement live on stream.

[**Download**](https://github.com/pufixluv1984-bit/keys-mouse/releases/latest) · [Русская версия](README.ru.md)

<img src="docs/demo.gif" alt="Keys & Mouse overlay in action" width="760">

</div>

## Features

- **Two layouts.** *Compact* for shooters (1–4, Tab, QWER, Shift, ASDF, Ctrl, Alt, Space) and *Extended* with F1–F6, 1–6, QWERT and ASDFG for MMOs and anything with more binds.
- **Mouse panel.** M1 / wheel / M2, optional M4 / M5, and a pad that draws your mouse movement as a trail.
- **Scroll counter.** Fast scrolling pops up a `9x` counter next to the wheel.
- **Distance.** How many metres your mouse has travelled (set your DPI for exact numbers).
- **Replace keys.** Don't use F but use Z? Swap any key in two clicks.
- **Your own image** on the mouse pad, with area picking, zoom and dimming.
- **Colors and shape.** Highlight color, key and text colors, opacity, glow, depth and corner radius.
- **Live settings window**, in English and Russian, that you can also dock right inside OBS.
- **Light on your PC.** One ~70 KB program, about 35 MB of RAM, close to zero CPU while idle. Nothing to install, no .NET download, works on any Windows 10 / 11.

<p align="center"><img src="docs/extended.png" alt="Extended layout" width="700"></p>

## Install

1. Download **KeysMouse.exe** from [Releases](https://github.com/pufixluv1984-bit/keys-mouse/releases/latest) and put it in any folder you like, e.g. `Documents\KeysMouse`.
2. Run it. Windows asks for administrator rights: click **Yes** (see [why](#why-administrator-rights)).
   - If Windows shows *"Windows protected your PC"*, click **More info → Run anyway**. The program is not signed with a paid certificate, that's all this warning means. You can read the whole source here or [build it yourself](#build-from-source).
3. A keyboard icon appears in the tray (next to the clock). The program is running.

To start it together with Windows, press <kbd>Win</kbd>+<kbd>R</kbd>, type `shell:startup`, and put a shortcut to `KeysMouse.exe` into the folder that opens.

## Add it to OBS

1. In your scene click **+** under *Sources* → **Browser**.
2. Set:
   - **URL:** `http://127.0.0.1:16899/overlay`
   - **Width:** `920`, **Height:** `380`
   - leave everything else as is.
3. Click **OK**. Move and resize the widget like any other source. It always fills its frame and stays centered, so you can scale it freely.

> Tip: right-click the tray icon → **Copy OBS link** to copy the URL.

## Settings

Double-click the tray icon (or right-click → **Open settings**). Everything changes live, both in the preview and on stream, and is saved automatically.

<p align="center"><img src="docs/settings-en.png" alt="Settings window" width="700"></p>

### Settings inside OBS

You can dock the settings window in OBS so you don't need a browser:

1. OBS menu **Docks → Custom Browser Docks…**
2. Name: `Keys & Mouse`, URL: `http://127.0.0.1:16899/settings`
3. Click **Apply**. The panel can be docked anywhere in the OBS window.

### Replace keys

Click **Change** next to *Replace keys*. All keys get a dashed outline. Click the key you want to replace, then press the key you actually use. **Esc** cancels, **Done** finishes, **Restore all** brings the original layout back.

<p align="center"><img src="docs/remap-en.png" alt="Replacing a key" width="700"></p>

### Mouse pad image

Click **Choose…** next to *Image*. A window opens where you drag the picture to pick the visible area and zoom with the mouse wheel or slider. To pick a different area later, click **Area**. The original picture is kept, so quality doesn't drop.

<p align="center"><img src="docs/crop-en.png" alt="Picking the image area" width="700"></p>

## How it works

```
keyboard / mouse ──► KeysMouse.exe ──► ws://127.0.0.1:16899 ──► OBS browser source
                     (tray program)      (only on your PC)        (the widget)
```

- **KeysMouse.exe** reads input through *Windows Raw Input*, the same read-only API games use for mouse input. It does not hook, inject or modify anything, and it never touches the game process.
- It serves the widget and the settings page on `127.0.0.1`, which is reachable only from your own computer. Other websites can't connect to it.
- The widget in OBS draws only when something changes, so it costs almost nothing while you're not pressing keys.
- Settings are stored in `%APPDATA%\KeysMouse`.

### Why administrator rights

Windows doesn't let normal programs see input sent to programs that run as administrator. Many games run that way (anti-cheat), and so does OBS when started as administrator (needed for game capture in some games). Without admin rights the widget would freeze as soon as you click into the game. The program uses these rights only to read input; it does not change your system.

## FAQ

**The widget shows nothing.** Make sure KeysMouse is running (tray icon) and the OBS source URL is `http://127.0.0.1:16899/overlay`. Right-click the source → **Refresh**.

**It works on the desktop but not in the game.** KeysMouse is running without administrator rights. Right-click the tray icon → **Restart as administrator**.

**Port 16899 is already in use.** Start it with another port: `KeysMouse.exe --port 16900` and use that port in the OBS URLs.

**Is it safe with anti-cheat?** It only reads input the way any overlay or macro-free input viewer does and doesn't interact with the game. Still, no third-party tool can promise what every anti-cheat will do; use it at your own risk.

**How do I remove it?** Exit from the tray menu, delete `KeysMouse.exe` and the `%APPDATA%\KeysMouse` folder.

## Build from source

Needs only Windows (the C# compiler of .NET Framework 4 comes with it):

```powershell
.\build.ps1
```

The result is `dist\KeysMouse.exe`. The web files in `web\` are packed into the exe.

```
src/KeysMouse.cs   tray program: Raw Input, local HTTP + WebSocket server
src/app.manifest   asks for administrator rights, DPI awareness
web/widget.js      the widget renderer, shared by the overlay and the settings preview
web/overlay.html   the OBS browser source
web/settings.html  the settings window
```

## License

[MIT](LICENSE)
