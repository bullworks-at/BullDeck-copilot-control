# Copilot Control for BullDeck

*[Deutsche Version](README.md)*

A plugin in the **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck): **one key for Copilot** that adapts to the active program.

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

## Build and test

- **With BullDeck:** if this repository sits next to `BullDeck`, BullDeck's `build.bat` builds it as well.
- **As a package:** `pack.ps1` creates `out\CopilotControl-<version>.streamDeckPlugin` (import in BullDeck via "Plugins verwalten …").
- **Tests:** `test.bat`.

## License

PolyForm Strict 1.0.0 – see [LICENSE](LICENSE), © 2026 bullworks-at. Noncommercial use is permitted; modifying and redistributing are not.
