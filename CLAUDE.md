# Copilot Control (BullDeck-Plugin)

Eine Copilot-Taste. Kennung `com.github.bullworks-at.copilotcontrol` (Aktion `.toggle`). Allgemeine Regeln: siehe `..\..\CLAUDE.md`.

- Aktives Programm (Prozess des Vordergrundfensters, `Targets.Classify`): WINWORD, EXCEL, POWERPNT, OUTLOOK (klassisch), olk (neues Outlook), ONENOTE, msedge → Copilot-Bereich umschalten; alles andere → Copilot-App (`ms-copilot:`, Prozesse `Copilot`/`M365Copilot`), ist sie vorne → minimieren (einstellbar).
- Umschalten per UI Automation: Schaltfläche mit Beschriftung „Copilot“ (`Targets.ButtonNames`), Toggle- vor Invoke-Pattern; Chromium (neues Outlook, Edge) vorher mit WM_GETOBJECT anstupsen. Edge-Ersatz: Strg+Umschalt+. — Office hat keinen Ersatz (→ Hinweis + Copilot-App).
- Alle UIA-Aufrufe auf einem MTA-Thread (`Worker`). Abgleich alle 0,5 s: Ziel und ob der Bereich offen ist (nur über die gemerkte Schaltfläche, Suche einmal je Fenster bzw. max. alle 10 s).
- Beschriftungen nicht an allen Office-Versionen verifiziert – bei Problemen `CopilotControl.exe probe [--all]` und `Targets.ButtonNames` anpassen.
- Tastenbild: Programmsymbol des Ziels, zur Laufzeit aus der .exe gelesen (`AppIcons`, PrivateExtractIcons → eigener PNG-Schreiber). Office-/Edge-/Copilot-Symbole nie ins Repo; ohne Symbol das eigene Funkel-Symbol. Kein Programmname auf der Taste.
- Tests: `tests/CopilotControl.Tests` (`test.bat`).
- Hochladen und Release: `push.bat` eine Ebene höher in `BullDeck-Projekte` (für alle Repos gemeinsam; Beschreibung in `BullDeck\CLAUDE.md`). Im Repo selbst gibt es keine `push.bat`.
