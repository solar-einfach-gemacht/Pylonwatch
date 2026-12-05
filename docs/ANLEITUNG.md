# Anleitung: Von null bis zum laufenden System

Diese Anleitung ist für Einsteiger geschrieben. Du brauchst keine Programmierkenntnisse. Du tippst nur ein paar Befehle ein, die du kopieren kannst.
Plane für das erste Mal etwa eine Stunde ein.

**Inhalt**
1. [Was du brauchst](#1-was-du-brauchst)
2. [Raspberry Pi vorbereiten](#2-raspberry-pi-vorbereiten)
3. [Mit dem Raspberry Pi verbinden](#3-mit-dem-raspberry-pi-verbinden)
4. [Programm installieren (ein Befehl)](#4-programm-installieren-ein-befehl)
5. [Dashboard öffnen und Akkus verbinden](#5-dashboard-öffnen-und-akkus-verbinden)
6. [Optional: Victron Cerbo GX anbinden](#6-optional-victron-cerbo-gx-anbinden)
7. [Optional: E-Mail-Benachrichtigung](#7-optional-e-mail-benachrichtigung)
8. [Im Alltag](#8-im-alltag)
9. [Aktualisieren, sichern, entfernen](#9-aktualisieren-sichern-entfernen)
10. [Nur ausprobieren: unter Windows](#10-nur-ausprobieren-unter-windows)
11. [Sicherheit](#11-sicherheit)

---

## 1. Was du brauchst

**Hardware**
- **Raspberry Pi** (Modell 2, 3, 4, 5 oder Zero 2 W) mit **Netzteil** und **microSD-Karte** (16 GB oder mehr). Ein Raspberry Pi 1 oder der erste Zero funktioniert nicht.
- **Ein USB-RS232-Adapter pro Gruppe.** Bei einem LV-Hub mit drei Gruppen brauchst du drei Adapter, jeweils für den **Master** der Gruppe. Das ist der Akku, an dem du auch die Konsole anschließt, wenn du ihn mit BatteryView ausliest.
- **Das Konsolen-Kabel** (RJ45 auf RS232/DB9) für jeden Master. Das ist dasselbe Kabel, das du für BatteryView benutzt.
- Ein **Heimnetz** (LAN-Kabel oder WLAN). Für die Einrichtung brauchst du außerdem einen Windows-PC, Mac oder Linux-PC.

**Empfehlung: galvanisch getrennte Adapter.** Ein normaler USB-RS232-Adapter verbindet die Masse der Akkus direkt mit der Masse des Raspberry Pi. Weil die Akkus
über ihr Gehäuse geerdet sind, kann dadurch ein Ausgleichsstrom über die dünne Signalleitung fließen, im ungünstigen Fall bei einem Fehler. Adapter mit
**galvanischer Trennung** (Suchbegriff: "isolated USB to RS232 converter") verhindern das. Sie kosten etwas mehr. Ob die Konsole am Akku selbst getrennt ist, wissen wir
nicht sicher, deshalb ist die Trennung am Adapter die sichere Wahl. Es funktioniert aber auch mit normalen Adaptern.

**Software**
- Du installierst nichts auf deinem PC, außer eventuell ein Programm für die Verbindung zum Raspberry Pi (SSH). Unter Windows 11 ist es bereits eingebaut.

**Unterstützte Akkus:** Entwickelt und getestet mit **Pylontech US2000C** (Verbindung mit 115200 Baud). Andere Modelle mit demselben Konsolen-Befehlssatz sollten
funktionieren, sind aber nicht getestet. Ältere Modelle (z. B. US2000B) verwenden oft eine andere Geschwindigkeit, die im Programm derzeit nicht einstellbar ist.

---

## 2. Raspberry Pi vorbereiten

1. Installiere auf deinem PC das kostenlose Programm **Raspberry Pi Imager** (Webseite: raspberrypi.com/software).
2. Stecke die microSD-Karte in deinen PC und starte den Imager.
3. Wähle das **Gerät** (dein Raspberry-Pi-Modell).
4. Wähle als Betriebssystem **Raspberry Pi OS (other) → Raspberry Pi OS Lite**. Nimm die **64-Bit-Version**, wenn dein Modell sie unterstützt (Pi 3, 4, 5, Zero 2 W). Beim Pi 2 gibt es nur 32 Bit. Beides funktioniert. Das Programm erkennt das selbst.
5. Wähle deine **SD-Karte** aus (Vorsicht, sie wird gelöscht).
6. Der Imager fragt, ob du die Einstellungen anpassen willst. Klicke auf **Einstellungen bearbeiten** und trage ein:
   - **Hostname:** `pylontech`
   - **Benutzername und Passwort:** frei wählbar. Merke dir beides gut.
   - **WLAN** (nur wenn du kein LAN-Kabel benutzt): Name und Passwort deines WLANs.
   - **Zeitzone:** `Europe/Berlin`, **Tastaturlayout:** `de`
   - Im Reiter **Dienste: SSH aktivieren** (Anmeldung mit Passwort).
7. Speichern, **Schreiben** klicken und warten.
8. Stecke die SD-Karte in den Raspberry Pi, schließe das Netzteil an und warte **2 bis 3 Minuten**.

---

## 3. Mit dem Raspberry Pi verbinden

Du steuerst den Pi über ein Textfenster auf deinem PC (SSH). Das Fenster ist das "Terminal".

**Unter Windows 11:**
1. Öffne das Startmenü, tippe `PowerShell` ein und drücke Enter.
2. Tippe (mit deinem Benutzernamen) und drücke Enter:
   ```
   ssh DEINBENUTZERNAME@pylontech.local
   ```
3. Beim ersten Mal fragt Windows nach einer Bestätigung. Tippe `yes` und Enter.
4. Gib dein Passwort ein. **Es erscheinen dabei keine Zeichen**, das ist normal. Mit Enter bestätigen.
5. Wenn vorne dein Benutzername und `@pylontech` steht, bist du auf dem Raspberry Pi.

**Funktioniert `pylontech.local` nicht?** Dann suche die IP-Adresse deines Pi in deinem Router (bei der Fritzbox: Heimnetz → Netzwerk) und benutze sie, zum Beispiel
`ssh DEINBENUTZERNAME@192.168.178.50`.

**Alternative:** Das kostenlose Programm **MobaXterm** oder **PuTTY** erledigt dasselbe mit einer Oberfläche.

---

## 4. Programm installieren (ein Befehl)

Gib im Terminal diesen Befehl ein (am besten kopieren und mit Rechtsklick einfügen), dann Enter:

```
curl -fsSL https://github.com/solar-einfach-gemacht/PylonWatch/releases/latest/download/install.sh | bash
```

**Was dabei passiert:**
1. Das Skript erkennt, welchen Raspberry Pi du hast (32 oder 64 Bit), und lädt das **passende Programm** von GitHub herunter.
2. Es **prüft die Datei** mit einer Prüfsumme. Stimmt sie nicht, bricht es ab, ohne etwas zu installieren.
3. Es installiert das Programm in den Ordner `pylontech` in deinem Benutzerordner.
4. Es richtet den **Autostart** ein. Dabei kann es nach deinem Passwort fragen.
5. Am Ende zeigt es die **Adresse des Dashboards**.

Das Programm läuft jetzt und startet bei jedem Einschalten des Pi von selbst, auch nach einem Stromausfall.

**Fehlermeldung "curl: command not found"?** Installiere es mit `sudo apt install -y curl` und gib den Befehl noch einmal ein.

---

## 5. Dashboard öffnen und Akkus verbinden

1. Stecke den **ersten USB-RS232-Adapter** an den Raspberry Pi und das Konsolen-Kabel an den **Master der Gruppe 1**.
2. Öffne auf deinem PC oder Handy im Browser die Adresse, die das Skript am Ende angezeigt hat, zum Beispiel
   `http://192.168.178.50:5000` (oder `http://pylontech.local:5000`).
3. Es erscheint die Seite **"System verbinden"**. Wähle bei **Gruppe 1** den Adapter aus. Die Einträge heißen zum Beispiel
   `/dev/serial/by-id/usb-FTDI_…`. Der hintere Teil ist die **Seriennummer** deines Adapters. Dadurch erkennt der Pi den Adapter immer wieder, auch nach einem Neustart oder wenn du ihn in
   einen anderen USB-Anschluss steckst.
4. Klicke auf **Verbinden**. Nach kurzer Zeit erscheinen die Akkus der Gruppe.
5. **Weitere Gruppen:** Stecke den nächsten Adapter an. Lade die Seite neu (F5). In der Liste taucht ein **neuer** Eintrag auf. Öffne oben **Einstellungen**, wähle den Eintrag bei
   **Gruppe 2**, scrolle nach unten und klicke auf **Speichern**. Genauso mit Gruppe 3. **Beschrifte die Kabel** mit 1, 2 und 3.
6. In den Einstellungen steht bei jeder Gruppe ein grünes "verbunden", wenn alles klappt.

**Die Liste ist leer oder zeigt nur "Suche Ports…"?** Adapter abziehen und wieder einstecken, die Seite neu laden. Wenn es dann nicht klappt, hilft der Abschnitt "Keine Ports in der Liste" in
[PROBLEME](PROBLEME.md).

**Kontrolle mit einem Neustart:** Gib im Terminal `sudo reboot` ein. Nach etwa einer Minute muss das Dashboard wieder da sein, mit allen Akkus. Dann ist alles dauerhaft eingerichtet.

---

## 6. Optional: Victron Cerbo GX anbinden

Wenn du einen **Cerbo GX** hast, kann er dem Programm den Ladestand (SOC) liefern. Dann muss das Programm die Akkus nur noch lesen, wenn gemessen werden soll, und du hast zusätzlich eine
**Live-Anzeige des Gesamtsystems** und einen lückenlosen Tagesverlauf.

**Per MQTT (empfohlen, auf Millivolt genau):**
1. Am Cerbo: **Einstellungen → Dienste → MQTT** einschalten (im LAN ohne Verschlüsselung).
2. Am Cerbo: **Einstellungen → VRM-Onlineportal** die **Portal-ID** ablesen (eine Folge aus Zahlen und Buchstaben).
3. Im Dashboard: **Einstellungen → Cerbo GX**. Bei "SOC-Quelle" **"Vom Cerbo per MQTT"** wählen, die **IP-Adresse des Cerbo** und die **Portal-ID** eintragen und **Speichern**.
4. Das Programm testet sofort und zeigt, ob Daten ankommen.

**Per Modbus TCP (Alternative):** Am Cerbo **Einstellungen → Dienste → Modbus/TCP** einschalten. Die **Unit-ID des Batterie-Dienstes** findest du dort unter "Verfügbare Dienste".
Der Cerbo liefert niedrigste und höchste Zellspannung hier nur in 10-mV-Schritten.

Alle Felder sind in [EINSTELLUNGEN](EINSTELLUNGEN.md#cerbo-gx-optional) erklärt. Der Cerbo kennt nur das Gesamtsystem. Die Werte der einzelnen Akkus und Zellen kommen weiter über die Adapter.

---

## 7. Optional: E-Mail-Benachrichtigung

Du kannst den **Tagesbericht** morgens und **Alarme** sofort per E-Mail bekommen. Das funktioniert mit jedem E-Mail-Anbieter.

1. Dashboard → **Einstellungen → E-Mail-Benachrichtigung**.
2. **E-Mail-Anbieter** auswählen. Server, Port und Verschlüsselung werden ausgefüllt (es sind Vorschläge, du kannst sie ändern).
3. **Benutzername** (meist die E-Mail-Adresse) und **Passwort** eintragen. Bei **Gmail, iCloud und Yahoo** brauchst du ein **App-Passwort** statt deines normalen Passworts. Bei **GMX und web.de**
   muss in den Postfach-Einstellungen der Zugriff für externe Programme erlaubt sein.
4. **Empfänger** eintragen (mehrere mit Komma).
5. **Speichern und Test-Mail senden** klicken. Das Dashboard zeigt in Klartext, ob es geklappt hat oder woran es liegt.

Das Passwort wird in der Datei `settings.json` auf deinem Gerät gespeichert, **im Klartext**. Nimm deshalb am besten ein **eigenes Postfach** oder ein App-Passwort nur für diesen Zweck.

---

## 8. Im Alltag

Du musst fast nichts tun. Das Programm arbeitet allein.

- **Dashboard** (`http://IP-des-Pi:5000`): zeigt alle Akkus, den Zustand und die Warnungen.
- **Auswertung** (Knopf oben im Dashboard): Grafiken über alle Akkus, Tage und Monate.
- **Tagesbericht:** Jeden Tag nach Mitternacht wird ein Bericht erstellt und, wenn eingerichtet, ab der eingestellten Uhrzeit per Mail geschickt. Oben steht eine **Kurzfassung in normalen Sätzen**. Steht dort "Alle Akkus sind unauffällig", musst du nichts tun.
- **Monatsbericht:** Am 1. des Monats mit einem **Fazit über die Entwicklung** der Akkus.
- **Jetzt auslesen:** liest einmalig alle Akkus aus und speichert die Werte.
- **Live-Abfrage (10 Min):** liest zehn Minuten lang dauernd. Nur zum Zuschauen gedacht. Nicht dauerhaft nutzen, es belastet die Leitung und den Pi.

Was die Zahlen bedeuten, steht in [WERTE-VERSTEHEN](WERTE-VERSTEHEN.md).

---

## 9. Aktualisieren, sichern, entfernen

**Aktualisieren:** Gib im Terminal noch einmal den **Installationsbefehl** aus Schritt 4 ein. Einstellungen und Daten bleiben erhalten. Die Version steht unten im Dashboard.

**Daten sichern:** Alles liegt im Ordner `pylontech` im Benutzerordner des Pi, dort `data` (alle Aufzeichnungen und Berichte) und `settings.json` (deine Einstellungen).
Mit **PowerShell** auf dem PC kopierst du alles auf den PC:
```
scp -r DEINBENUTZERNAME@pylontech.local:~/pylontech/data C:\Sicherung
scp DEINBENUTZERNAME@pylontech.local:~/pylontech/settings.json C:\Sicherung
```
Mach das gelegentlich, zum Beispiel einmal im Monat. SD-Karten können ausfallen.

**Wiederherstellen:** Programm normal installieren, dann `data` und `settings.json` zurück in den Ordner `pylontech` kopieren und `sudo systemctl restart pylontech` eingeben.

**Platzbedarf:** Wenige Dutzend Megabyte pro Jahr. Prüfen mit `du -sh ~/pylontech/data`.

**Komplett entfernen:**
```
sudo systemctl disable --now pylontech
sudo rm /etc/systemd/system/pylontech.service
rm -rf ~/pylontech
```

**Nützliche Befehle**
| Befehl | Wirkung |
|---|---|
| `sudo systemctl status pylontech --no-pager` | läuft das Programm? (grün "active (running)" ist gut) |
| `sudo systemctl restart pylontech` | Programm neu starten |
| `sudo systemctl stop pylontech` | Programm anhalten |
| `journalctl -u pylontech -n 40 --no-pager` | die letzten Zeilen des Protokolls ansehen |

---

## 10. Nur ausprobieren: unter Windows

Die Windows-Version ist zum **Ausprobieren** gedacht. Sie läuft nur, solange ihr Fenster offen ist.

1. Lade `PylonWatch-Windows.zip` von der Seite **Releases** herunter.
2. Rechtsklick auf die Datei → **Alle extrahieren**.
3. Öffne den Ordner und starte **`PylontechDeluxe.exe`** per Doppelklick.
4. Windows warnt eventuell ("Der Computer wurde durch Windows geschützt", weil das Programm von keinem bekannten Hersteller signiert ist). Klicke auf **Weitere Informationen → Trotzdem ausführen**. Weitere Hinweise dazu stehen in [PROBLEME](PROBLEME.md#warnung-beim-download-oder-beim-start).
5. Erlaube bei der Frage der Windows-Firewall den Zugriff im privaten Netzwerk, wenn du das Dashboard auch von anderen Geräten ansehen willst.
6. Das Dashboard öffnet sich in einem eigenen Fenster. Wähle die COM-Ports deiner Adapter (zum Beispiel COM3) und klicke auf **Verbinden**.
7. Beenden: das schwarze Fenster schließen.

---

## 11. Sicherheit

- Das Dashboard hat **keinen Passwortschutz**. Jeder in deinem Heimnetz kann es öffnen und die Einstellungen ändern. Das ist im privaten Netz üblich, aber:
  - **Leite den Port 5000 niemals im Router ins Internet weiter.**
  - Wenn du Gäste in dein WLAN lässt, nutze das **Gästenetz** deines Routers, das vom Heimnetz getrennt ist.
  - Für den Zugriff von unterwegs nimm ein **VPN** (zum Beispiel WireGuard in der Fritzbox).
- Passwörter für E-Mail und Telegram stehen im Klartext in `settings.json`. Gib diese Datei nie weiter und lade sie nie ins Internet hoch.
- Das Programm sendet keine Daten an Dritte. Nur E-Mail und Telegram (wenn du sie einrichtest) und die Verbindung zu deinem Cerbo gehen über das Netz.
