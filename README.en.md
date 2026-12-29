# Copilot Control for BullDeck

*[Deutsche Version](README.md)*

A plugin in the **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck): **one key for Copilot** that adapts to the active program.

**Windows only** (10/11).

| Active program | One key press |
|---|---|
| Word, Excel, PowerPoint, OneNote | shows or hides the Copilot pane |
| Outlook (classic and new) | shows or hides the Copilot pane |
| Microsoft Edge | shows or hides the Copilot sidebar (fallback: Ctrl+Shift+.) |
| any other program | brings the Copilot app to the front or starts it; if it is already in front, it is minimized (configurable) |

The key shows "Copilot" (or the key title) at the top and below it, large, the **icon of the program** the next press goes to (Word, Outlook, Edge … or the Copilot app). The plugin reads these icons at runtime from the program files on your PC – they are not shipped with it. While the Copilot pane is open, a blue bar appears at the bottom.

> Copilot Control is not affiliated with Microsoft. "Microsoft", "Copilot", "Microsoft 365", "Edge" and the Office program names are trademarks of Microsoft Corporation. The key icon is an original drawing, not the Copilot logo.

## Requirements

- Windows 10/11, .NET 10 runtime or later.
- The Copilot pane in Office requires a matching licence (Microsoft 365 Copilot, or Microsoft 365 Personal/Family with Copilot). Without it the key cannot find the button, flashes a warning and opens the Copilot app instead.
- The ribbon must be visible (the Copilot button must not be hidden in the "…" overflow).

## How it works

Pressing a BullDeck key does not change the active window. The plugin therefore uses the foreground window's process to tell where you are working and finds the "Copilot" button there via **Windows UI Automation** (German and English UI), then triggers it without moving the mouse or keyboard. For the new Outlook and Edge (Chromium/WebView2) the accessibility tree is "nudged" first.

Office updates can rename the button. To check, run in the plugin folder:

```
CopilotControl.exe probe          (buttons with "Copilot" in their name)
CopilotControl.exe probe --all    (all buttons)
```

Then click into the program to check within 5 seconds. The result is written to `copilot-probe.log` next to the program. Log: `%LOCALAPPDATA%\bullworks-at\CopilotControl\copilot-control.log`.

## Dictation from the tablet and Send

Two more actions (BullDeck with a connected tablet running the BullDeck app only):

- **Dictation from the tablet:** hold the key and speak at the tablet, release to finish. The recognized text is typed into the Copilot input field of the program you are working in (also the Copilot app). Settings: language and whether to send right away. The key is red while listening. If the tablet cannot dictate (no microphone or speech recognition, older app), the key shows "nicht verfügbar" (not available).
- **Send:** submits the Copilot input (Enter).
- **Delete:** cancels a running dictation (nothing is inserted) or afterwards removes the last dictated text that has not been sent yet.

Speech recognition runs on the tablet; with the offline language pack installed there, without any internet. The input field is located via UI Automation (labels not verified on all versions); if it is not found, the text is typed where the cursor is.

## Install

- **With the BullDeck setup:** run [BullDeck-Setup.exe](https://github.com/bullworks-at/bulldeck/releases/latest/download/BullDeck-Setup.exe) and tick "Copilot Control" in the plugin list. If BullDeck is already installed, just run the setup again; it also updates the plugins.
- **By hand:** download `CopilotControl-<version>.streamDeckPlugin` from the [releases](https://github.com/bullworks-at/BullDeck-copilot-control/releases) and drop it onto the BullDeck window. With the Stream Deck app installed, double-click it.

## Build and test

```
dotnet publish CopilotControl.csproj -c Release -o out/com.github.bullworks-at.copilotcontrol.sdPlugin
dotnet test tests/CopilotControl.Tests/CopilotControl.Tests.csproj
```

- `pack.ps1` builds and packs the plugin as a `.streamDeckPlugin`, `test.bat` runs the tests.
- If this repository sits next to BullDeck (`..\BullDeck-copilot-control`), BullDeck's `build.bat` builds the plugin as well.
- For every published release GitHub runs the tests and attaches the package.

The tests check the program mapping, the button detection and the key image.

## Privacy

For dictation the plugin only receives the recognized text from BullDeck; the audio stays on the tablet.

The plugin **collects no data**, contains no statistics or telemetry and **transmits nothing** – neither to me (the developer, bullworks-at) nor to any other web service. It only operates the Copilot buttons or the Copilot app on your PC.

## License

PolyForm Strict 1.0.0 – see [LICENSE](LICENSE), © 2026 bullworks-at. Noncommercial use is permitted; modifying and redistributing are not.
