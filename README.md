# Copilot Control für BullDeck

*[English version](README.en.md)*

Ein Plugin im **Stream-Deck-Plugin-Format** für [BullDeck](https://github.com/bullworks-at/bulldeck): **eine Taste für Copilot**, die sich nach dem gerade aktiven Programm richtet.

**Läuft nur unter Windows** (10/11).

| Aktives Programm | Ein Druck auf die Taste |
|---|---|
| Word, Excel, PowerPoint, OneNote | blendet den Copilot-Bereich ein bzw. aus |
| Outlook (klassisch und neu) | blendet den Copilot-Bereich ein bzw. aus |
| Microsoft Edge | blendet die Copilot-Seitenleiste ein bzw. aus (notfalls per Strg+Umschalt+.) |
| jedes andere Programm | holt die Copilot-App nach vorne bzw. startet sie; ist sie schon vorne, wird sie minimiert (einstellbar) |

Die Taste zeigt oben „Copilot“ (bzw. den Anzeigetext) und darunter groß das **Symbol des Programms**, auf das der nächste Druck wirkt (Word, Outlook, Edge … bzw. die Copilot-App). Die Symbole liest das Plugin zur Laufzeit aus den Programmdateien auf deinem PC – sie werden nicht mitgeliefert. Ist der Copilot-Bereich offen, erscheint unten ein blauer Balken.

> Copilot Control steht in keiner Verbindung zu Microsoft. „Microsoft“, „Copilot“, „Microsoft 365“, „Edge“ und die Namen der Office-Programme sind Marken der Microsoft Corporation. Das Symbol auf der Taste ist eine eigene Zeichnung, nicht das Copilot-Logo.

## Voraussetzungen

- Windows 10/11, .NET 10 Runtime oder neuer.
- Den Copilot-Bereich in Office gibt es nur mit einer passenden Lizenz (Microsoft 365 Copilot bzw. Microsoft 365 Personal/Family mit Copilot). Ohne ihn findet die Taste die Schaltfläche nicht, meldet das kurz und öffnet stattdessen die Copilot-App.
- Das Menüband muss eingeblendet sein (die Copilot-Schaltfläche darf nicht nur im Überlauf „…“ stecken).

## Funktionsweise

Ein Druck auf eine BullDeck-Taste ändert das aktive Fenster nicht. Das Plugin erkennt daher am Prozess des Vordergrundfensters, wo du gerade arbeitest, und sucht dort per **Windows UI Automation** die Schaltfläche „Copilot“ (deutsch und englisch). Es löst sie aus, ohne Maus oder Tastatur zu bewegen. Beim neuen Outlook und bei Edge (Chromium/WebView2) werden die Bedienungshilfen vorher „angestupst“.

Office-Updates können die Schaltfläche umbenennen. Zur Prüfung im Plugin-Ordner ausführen:

```
CopilotControl.exe probe          (Schaltflächen mit „Copilot“ im Namen)
CopilotControl.exe probe --all    (alle Schaltflächen)
```

Danach innerhalb von 5 Sekunden in das zu prüfende Programm klicken. Das Ergebnis steht in `copilot-probe.log` neben dem Programm. Protokoll: `%LOCALAPPDATA%\bullworks-at\CopilotControl\copilot-control.log`.

## Diktat vom Tablet und Senden

Zwei weitere Aktionen (nur mit BullDeck und einem verbundenen Tablet mit der BullDeck-App):

- **Diktat vom Tablet:** Taste gedrückt halten und am Tablet sprechen, loslassen beendet. Der erkannte Text wird in das Copilot-Eingabefeld des Programms getippt, in dem du gerade arbeitest (auch in der Copilot-App). Einstellbar: Sprache und ob gleich gesendet wird. Während des Zuhörens ist die Taste rot. Kann das Tablet nicht diktieren (kein Mikrofon bzw. keine Spracherkennung, ältere App), zeigt die Taste „nicht verfügbar“.
- **Senden:** schickt die Eingabe im Copilot-Bereich ab (Enter).
- **Löschen:** bricht ein laufendes Diktat ab (nichts wird eingefügt) bzw. entfernt danach den zuletzt diktierten, noch nicht gesendeten Text wieder.

Die Spracherkennung läuft am Tablet; ist dort das Offline-Sprachpaket installiert, ganz ohne Internet. Das Eingabefeld wird per UI Automation gesucht (Beschriftungen nicht an allen Versionen geprüft); findet das Plugin es nicht, tippt es an die Stelle, an der der Cursor steht.

## Installieren

- **Mit dem BullDeck-Setup:** [BullDeck-Setup.exe](https://github.com/bullworks-at/bulldeck/releases/latest/download/BullDeck-Setup.exe) ausführen und „Copilot Control“ in der Plugin-Liste anhaken. Ist BullDeck schon installiert, das Setup einfach nochmal ausführen; das bringt auch die Plugins auf den neuesten Stand.
- **Von Hand:** `CopilotControl-<version>.streamDeckPlugin` unter [Releases](https://github.com/bullworks-at/BullDeck-copilot-control/releases) herunterladen und ins BullDeck-Fenster ziehen. Bei installierter Stream-Deck-App genügt ein Doppelklick.

## Bauen und testen

```
dotnet publish CopilotControl.csproj -c Release -o out/com.github.bullworks-at.copilotcontrol.sdPlugin
dotnet test tests/CopilotControl.Tests/CopilotControl.Tests.csproj
```

- `pack.ps1` baut und verpackt das Plugin als `.streamDeckPlugin`, `test.bat` führt die Tests aus.
- Liegt dieses Repository neben BullDeck (`..\BullDeck-copilot-control`), baut `build.bat` von BullDeck das Plugin gleich mit.
- Für jedes veröffentlichte Release laufen auf GitHub die Tests, und das Paket wird angehängt.

Die Tests prüfen die Zuordnung der Programme, die Erkennung der Schaltfläche und des Eingabefelds sowie die Tastenbilder.

## Datenschutz

Das Plugin **sammelt keine Daten**, enthält keine Statistik oder Telemetrie und **überträgt nichts** – weder an mich (den Entwickler, bullworks-at) noch an irgendeinen anderen Web-Dienst. Es bedient nur die Copilot-Schaltflächen bzw. die Copilot-App auf deinem PC. Beim Diktat bekommt es von BullDeck nur den erkannten Text; der Ton bleibt am Tablet.

## Lizenz

PolyForm Strict 1.0.0 – siehe [LICENSE](LICENSE), © 2026 bullworks-at. Nutzung für nicht-kommerzielle Zwecke erlaubt; Verändern und Weitergeben nicht.
