# Für Entwickler und Betreuer des Projekts

Diese Seite ist für alle, die das Programm **selbst bauen**, **ändern** oder ein **neues Release veröffentlichen** möchten. Zum bloßen Benutzen brauchst du sie nicht.

## Selbst bauen

Voraussetzung: das kostenlose [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
git clone https://github.com/solar-einfach-gemacht/Pylontech-multigroup.git
cd Pylontech-multigroup
dotnet run
```

Ein fertiges Paket für ein Zielsystem (zum Beispiel einen Raspberry Pi mit 32-Bit-System) erzeugt:
```
dotnet publish PylontechDeluxe.csproj -c Release -r linux-arm --self-contained true -o out
```
Weitere Zielsysteme (`-r`): `linux-arm64`, `linux-x64`, `win-x64`.

## Aufbau des Projekts

| Datei | Aufgabe |
|---|---|
| `Program.cs` | Hauptschleife: verbinden, abfragen, aufzeichnen, Entscheidung Sparmodus / Live |
| `GroupWorker.cs` | Abfrage einer Gruppe (ein Master, ein COM-Port) |
| `PylontechClient.cs`, `BatteryParser.cs` | Konsole des Akkus ansprechen und die Antworten auswerten |
| `WindowTracker.cs` | Entscheidet, wann in einem Ladestand-Fenster gemessen wird (normaler und langsamer Takt) |
| `DataRecorder.cs` | Speichert die Messwerte als CSV pro Tag |
| `DailyAnalyzer.cs`, `Monthly.cs` | Tages- und Monatsauswertung |
| `HealthEvaluator.cs` | Bewertung (Score, Auffälligkeiten, Infokarten) |
| `Monitoring.cs` | Warnungen, Berichte, Hintergrundaufgaben, E-Mail- und Telegram-Versand |
| `Mail.cs` | SMTP-Client (SSL/TLS und STARTTLS) ohne Zusatzpakete |
| `Cerbo.cs`, `ModbusClient.cs` | Anbindung des Victron Cerbo GX (MQTT und Modbus TCP), ohne Zusatzpakete |
| `WebRenderer.cs` | Webserver, Dashboard-Seite und Schnittstellen |
| `AnalysisPage.cs`, `AnalysisApi.cs` | Auswertungsseite mit Grafiken (ohne externe Bibliotheken) |
| `Settings.cs` | Einstellungen (`settings.json`) und deren Prüfung |
| `Platform.cs` | Unterschiede Windows / Linux, Programmversion |
| `install.sh` | Installation und Update für Raspberry Pi und Linux |

Das Projekt braucht nur ein Zusatzpaket (`System.IO.Ports`) und läuft ohne Datenbank. Alle Daten liegen als einfache Dateien im Ordner `data`.

## Ein neues Release veröffentlichen

Der gesamte Ablauf geschieht im Browser. Du brauchst kein Programm auf dem eigenen Rechner.

1. Lade deine Änderungen auf GitHub hoch (**Add file → Upload files**) und warte, bis unter **Actions** der Lauf "Programm bauen" einen grünen Haken hat. Das ist der Test, ob alles baut.
2. Gehe im Repository zu **Releases → Draft a new release**.
3. Bei **Choose a tag** eine neue Versionsnummer eintippen, zum Beispiel `v1.0.1`, und **Create new tag on publish** wählen.
4. Gib einen Titel ein und beschreibe unter **Describe this release** die Änderungen (oder **Generate release notes** klicken). Trage sie auch in `CHANGELOG.md` ein.
5. Klicke auf **Publish release**.
6. Unter **Actions** startet der Lauf "Release erstellen". Er baut die Pakete für alle Systeme und hängt sie an das Release an (`Pylontech-Watch-…`, `SHA256SUMS.txt`, `install.sh`). Das dauert etwa zwei bis fünf Minuten.
7. Kontrolliere auf der Release-Seite, dass die Dateien erscheinen. Teste die Installation auf einem Gerät mit dem Installationsbefehl.

**Versionsnummern:** `v1.0.0` = große Änderung . kleine Funktion . Fehlerbehebung. Die Nummer erscheint im Programm unten im Dashboard und im Protokoll.

**Wichtig:** Die Dateinamen der Pakete sind bewusst **ohne Versionsnummer** (`Pylontech-Watch-RaspberryPi-64bit.tar.gz`), damit der Befehl `…/releases/latest/download/…` immer die aktuelle Version findet.
Vorabversionen (als "pre-release" markiert) werden von `latest` nicht erfasst.

## Beiträge

Fehler und Ideen kannst du unter **Issues** melden. Änderungen am Code bitte als **Pull Request**. Beschreibe, was sich ändert und wie du es getestet hast.
