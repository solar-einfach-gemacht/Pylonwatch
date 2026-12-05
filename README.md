# PylonWatch

**Ein kostenloses Programm, das Pylontech-Akkus rund um die Uhr im Blick behält.**
Es liest die Akkus über den Konsolen-Anschluss aus, zeichnet alle Zellspannungen auf, bewertet den Zustand jedes einzelnen Akkus und
warnt dich, wenn sich ein Akku verschlechtert. Bedienen kannst du alles über eine Webseite im eigenen Heimnetz, auch vom Handy aus.

Entwickelt für Anlagen mit mehreren Akkus (zum Beispiel 18 x Pylontech US2000C an einem LV-Hub, aufgeteilt in drei Gruppen mit je einem Master).
Es läuft am besten dauerhaft auf einem Raspberry Pi.

> **Wichtig:** Das ist ein Hobby-Projekt, kein Produkt des Akku-Herstellers. Die Bewertung des Zustands beruht auf Faustregeln und ersetzt keine Kapazitätsmessung.
> Siehe [Haftung und Hinweise](#haftung-und-hinweise).

## Was kann das Programm?

- **Zellspannungen aller Akkus aufzeichnen**, auch bei mehreren Gruppen gleichzeitig (ein USB-RS232-Adapter pro Gruppe).
- **Akkus schonen:** Die Zellen werden nur bei bestimmten Ladeständen gemessen (zum Beispiel beim Ladeende), nicht dauernd.
- **Zustand bewerten:** Jeder Akku bekommt eine Note von 0 bis 100 und die Einstufung Gut, Beobachten, Auffällig oder Kritisch.
- **Entwicklung über Monate zeigen:** Wird ein Akku langsam schlechter? Dafür gibt es Tages- und Monatsberichte und Grafiken.
- **Warnen:** per E-Mail (jeder Anbieter) oder Telegram, zum Beispiel wenn ein Akku nicht mehr antwortet oder zu heiß wird.
- **Optional mit Victron Cerbo GX:** Der Ladestand kommt dann vom Cerbo (MQTT oder Modbus), dadurch müssen die Akkus noch seltener abgefragt werden. Dazu gibt es eine Live-Anzeige des Gesamtsystems.
- **Auswertungsseite mit Grafiken:** Übersicht über alle Akkus und Tage, Verlauf, einzelne Zellen, Ladeende, Ladestand-Streuung, Monate.
- Läuft ohne Internet und ohne Cloud. Alle Daten bleiben bei dir.

## Worauf muss ich im Alltag eigentlich achten?

Du musst nicht jeden Tag alle Kurven studieren. Für die Praxis reichen zwei einfache Blicke:

1. **Zelldrift am Ladeende (unter 30 mV):** Entscheidend ist der Unterschied zwischen der höchsten und der niedrigsten Zelle, wenn der Akku voll ist. Bleibt der Wert unter ca. **30 mV**, ist alles im grünen Bereich.
2. **Einzelzellen im Blick behalten:** Reißt immer wieder **dieselbe Zelle** nach oben (oder unten) aus? PylonWatch prüft das automatisch im Hintergrund, zeigt es im Reiter **Akku-Detail** im Vergleich zu früheren Messungen und meldet dauerhafte Ausreißer im Tages- und Monatsbericht.

Steht oben im Tagesbericht *„Alle Akkus sind unauffällig“*, musst du gar nichts tun.

## Was brauchst du?

| Was | Hinweis |
|---|---|
| Pylontech-Akkus mit Konsolen-Anschluss | entwickelt mit US2000C (115200 Baud). Andere Modelle sind nicht getestet. |
| Konsolen-Kabel (RJ45 auf RS232) | dasselbe Kabel, das du auch für BatteryView benutzt |
| USB-RS232-Adapter, einer pro Gruppe (Master) | am besten **galvanisch getrennt** (siehe Anleitung) |
| Raspberry Pi 2, 3, 4, 5 oder Zero 2 W | mit SD-Karte (16 GB oder mehr) und Netzteil |
| Heimnetz (LAN oder WLAN) | |

## Konsolen-Kabel selbst anschließen (z. B. mit Innomaker USB-RS232)

Wenn du statt eines fertigen Konsolen-Kabels ein normales Netzwerkkabel (Patchkabel) abschneidest und an einen **Innomaker USB-RS232-Adapter** mit Schraubklemme anschließt, werden nur drei Adern benötigt.

**Wichtig:** Die kleine **Jumper-Brücke** oben neben der `RX`-Klemme muss **gezogen** werden, sonst funktioniert die Verbindung nicht!

| Klemme am Adapter (von oben) | Signal | RJ45-Pin (Pylontech) | Farbe bei T568B *(Standard-Patchkabel)* | Farbe bei T568A |
|---|---|---|---|---|
| **1. Klemme (oben)** | `RX` | Pin 7 | **Braun-Weiß** | Braun-Weiß |
| **2. Klemme** | `TX` | Pin 6 | **Grün** | Orange |
| **3. Klemme** | `GND` | Pin 8 | **Braun** | Braun |
| **4. & 5. Klemme** | – | – | *bleiben frei* | *bleiben frei* |

![Innomaker USB-RS232 Adapter](docs/innomaker-adapter.jpg)

![Verdrahtung und gezogene Brücke am Innomaker Adapter](docs/innomaker-verdrahtung.jpg)

## Schnellstart auf dem Raspberry Pi

1. Raspberry Pi mit **Raspberry Pi OS Lite** einrichten und per SSH verbinden. Eine Schritt-für-Schritt-Anleitung steht in der
   [**ANLEITUNG**](docs/ANLEITUNG.md).
2. Diesen **einen Befehl** im Terminal des Pi eingeben. Er lädt das passende Programm herunter, installiert es und richtet den Autostart ein:
   ```bash
   curl -fsSL [https://github.com/solar-einfach-gemacht/PylonWatch/releases/latest/download/install.sh](https://github.com/solar-einfach-gemacht/PylonWatch/releases/latest/download/install.sh) | bash
   ```
3. Im Browser **http://IP-Adresse-des-Pi:5000** öffnen, die USB-Adapter den Gruppen zuordnen. Fertig.

Der gleiche Befehl **aktualisiert** das Programm später. Deine Einstellungen und Daten bleiben dabei erhalten.

## Downloads

Alle Pakete findest du unter [**Releases**](../../releases/latest). Wenn du den Installationsbefehl oben benutzt, brauchst du sie nicht von Hand herunterzuladen.

| Gerät | Datei |
|---|---|
| Raspberry Pi mit 64-Bit-System (Befehl `uname -m` zeigt `aarch64`) | `PylonWatch-RaspberryPi-64bit.tar.gz` |
| Raspberry Pi mit 32-Bit-System (Befehl `uname -m` zeigt `armv7l`) | `PylonWatch-RaspberryPi-32bit.tar.gz` |
| Linux-PC (64 Bit) | `PylonWatch-Linux-PC-64bit.tar.gz` |
| Windows-PC (nur zum Ausprobieren, läuft nur solange das Fenster offen ist) | `PylonWatch-Windows.zip` |
| Prüfsummen zum Kontrollieren der Downloads | `SHA256SUMS.txt` |

**Warnung beim Download oder Start?** Browser und Windows warnen bei neuen Programmen, die nicht von einem bekannten Hersteller signiert sind,
oft pauschal ("wird nicht häufig heruntergeladen", "unbekannter Herausgeber"). Warum das so ist, wie du die Datei prüfst und wie du
trotzdem sicher weitermachst, steht in [**PROBLEME**](docs/PROBLEME.md#warnung-beim-download-oder-beim-start).

## Dokumentation

| Datei | Inhalt |
|---|---|
| [**ANLEITUNG**](docs/ANLEITUNG.md) | Von null bis zum laufenden System, Schritt für Schritt für Einsteiger |
| [**EINSTELLUNGEN**](docs/EINSTELLUNGEN.md) | Jede Einstellung im Dashboard erklärt, mit empfohlenen Werten |
| [**WERTE-VERSTEHEN**](docs/WERTE-VERSTEHEN.md) | Was bedeuten Zelldifferenz, Score, Ladeende, Berichte? Was tun bei Auffälligkeiten? |
| [**PROBLEME**](docs/PROBLEME.md) | Fehlerbehebung und häufige Fragen |
| [BEWERTUNG](BEWERTUNG.md) | Kurzfassung der Bewertungsregeln |
| [FÜR ENTWICKLER](docs/FUER-ENTWICKLER.md) | Selbst bauen, Aufbau des Projekts, Release erstellen |

## Haftung und Hinweise

- Das Programm wird **ohne jede Gewähr** zur Verfügung gestellt (siehe Lizenz). Die Nutzung erfolgt auf eigene Verantwortung.
- Pylontech, Victron, Raspberry Pi und weitere genannte Namen sind Marken ihrer jeweiligen Inhaber. Dieses Projekt steht in keiner Verbindung zu ihnen.
- Prüfe, ob die Nutzung der Konsolen-Schnittstelle zu den Bedingungen und der Garantie deines Herstellers oder Händlers passt.
- Die **Bewertung des Akku-Zustands** (Score, Einstufung, Fazit) ist eine **Orientierung auf Grundlage von Erfahrungswerten**. Sie ist weder ein Gutachten noch ein Ersatz für Messungen oder Herstellerangaben. Eine Kapazität in kWh kann das Programm nicht messen.
- **Das Dashboard hat keinen Passwortschutz.** Betreibe es nur im eigenen Heimnetz und leite den Port 5000 niemals im Router ins Internet weiter.
- **Datenschutz:** Das Programm speichert alle Daten ausschließlich auf deinem Gerät. Es sendet nichts an den Entwickler und enthält keine Telemetrie. Nur wenn du E-Mail oder Telegram einrichtest, verbindet es sich mit diesen Diensten.

## Mitmachen und Fehler melden

Du hast ein Problem, eine Frage oder einen Verbesserungsvorschlag? Eröffne unter [**Issues**](../../issues/new/choose) einen Eintrag. Die Vorlage fragt
die wichtigsten Angaben ab. Bitte entferne vor dem Einfügen von Protokollen Passwörter und persönliche Daten.

## Lizenz

Siehe die Datei [LICENSE](LICENSE).
