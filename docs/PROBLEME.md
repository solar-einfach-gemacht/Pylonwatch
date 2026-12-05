# Probleme lösen und häufige Fragen

**Inhalt**
- [Warnung beim Download oder beim Start](#warnung-beim-download-oder-beim-start)
- [Installation](#installation)
- [Das Dashboard ist nicht erreichbar oder lädt nicht](#das-dashboard-ist-nicht-erreichbar-oder-lädt-nicht)
- [Keine Ports in der Liste](#keine-ports-in-der-liste)
- [Adapter ist verbunden, aber es erscheinen keine Akkus](#adapter-ist-verbunden-aber-es-erscheinen-keine-akkus)
- [Die Werte ändern sich kaum](#die-werte-ändern-sich-kaum)
- [Es kommt keine E-Mail](#es-kommt-keine-e-mail)
- [Cerbo](#cerbo)
- [Zeit und Datum](#zeit-und-datum)
- [Häufige Fragen](#häufige-fragen)
- [So meldest du ein Problem](#so-meldest-du-ein-problem)

---

## Warnung beim Download oder beim Start

Beim Herunterladen oder Starten kann eine Warnung erscheinen, zum Beispiel:
- **Firefox:** "Diese Datei enthält einen Virus oder Malware" oder eine Download-Information mit Ausrufezeichen.
- **Chrome/Edge:** "wird nicht häufig heruntergeladen" oder "kann dem Gerät schaden".
- **Windows:** "Der Computer wurde durch Windows geschützt" (Microsoft Defender SmartScreen) beim Start der `.exe`.

**Warum das passiert:** Browser und Windows prüfen neue Dateien gegen Reputationsdienste. Ein **neues, kaum heruntergeladenes** Programm ohne bekannten Herausgeber bekommt dort pauschal eine
Warnung, auch wenn es harmlos ist. Eine kostenpflichtige **Signatur** (Code-Signing-Zertifikat) würde das vermeiden. Für ein kostenloses Hobbyprojekt ist sie üblicherweise nicht vorhanden. Das heißt **nicht**, dass die Datei gefährlich ist.
Es heißt aber auch, dass du selbst prüfen solltest, bevor du fortfährst. So geht das:

**1. Lade nur von der offiziellen Seite herunter:** dem Bereich **Releases** dieses Repositorys auf GitHub. Lade Programme nicht von Weiterleitungen oder fremden Seiten.

**2. Prüfe die Prüfsumme (Fingerabdruck).** Bei jedem Release liegt die Datei `SHA256SUMS.txt`. Sie enthält zu jeder Datei einen langen Wert. Berechne den Wert deiner heruntergeladenen Datei und vergleiche ihn:
- **Windows (PowerShell):**
  ```
  Get-FileHash "$env:USERPROFILE\Downloads\PylonWatch-Windows.zip" -Algorithm SHA256
  ```
- **Linux / Raspberry Pi:**
  ```
  sha256sum PylonWatch-RaspberryPi-64bit.tar.gz
  ```
  Stimmt der Wert mit dem in `SHA256SUMS.txt` überein, ist es genau die Datei, die GitHub aus dem öffentlichen Programmcode gebaut hat. Weicht er ab, lösche die Datei und lade sie neu herunter.

**3. Prüfe die Datei zusätzlich** (empfohlen):
- Rechtsklick auf die Datei → **Mit Microsoft Defender überprüfen** (Windows).
- Lade sie auf **virustotal.com** hoch. Vereinzelte Treffer mit allgemeinen Namen von kleineren Programmen sind meist Fehlalarme. Melden dagegen mehrere große Hersteller eine konkrete Schadsoftware, benutze die Datei nicht und melde es hier bei **Issues**.

**4. Wenn alles stimmt:**
- **Firefox:** Klicke in der Download-Liste auf den Eintrag und dann auf **Download erlauben**.
- **Windows SmartScreen:** Klicke auf **Weitere Informationen** und dann auf **Trotzdem ausführen**.

**Der einfachste Weg ohne Browser-Warnung:** Auf dem Raspberry Pi benutzt du den **Installationsbefehl** aus der Anleitung (`curl … | bash`). Er lädt das Paket ohne Browser herunter und **prüft die Prüfsumme automatisch**. Es erscheint keine Warnung.

**Was die Prüfung nicht beweist:** Eine übereinstimmende Prüfsumme zeigt, dass die Datei unverändert von GitHub stammt. Sie garantiert nicht, dass das Programm fehlerfrei ist. Der gesamte Programmcode ist in diesem Repository öffentlich einsehbar, und die Pakete
werden vor aller Augen von GitHub gebaut (Reiter **Actions**).

---

## Installation

**`curl: command not found`**
Installiere curl: `sudo apt install -y curl` und gib den Installationsbefehl noch einmal ein.

**Der Installationsbefehl meldet "Der Download hat nicht geklappt" oder einen Fehler 404**
Prüfe die Internetverbindung des Pi (`ping -c 3 github.com`). Gibt es unter **Releases** schon eine veröffentlichte Version? Wurde das Repository umbenannt, stimmt die Adresse im Befehl nicht mehr.

**"Exec format error" beim Start**
Das Paket passt nicht zu deinem System (32 gegen 64 Bit). Der Installationsbefehl wählt automatisch richtig. Hast du von Hand heruntergeladen, prüfe mit `uname -m`: `armv7l` = 32 Bit, `aarch64` = 64 Bit.

**"Permission denied"** bei den Adaptern oder dem Programm
- Programm nicht ausführbar: `chmod +x ~/pylontech/PylontechDeluxe`
- Keine Berechtigung auf die Adapter: `sudo usermod -aG dialout $USER`, danach `sudo systemctl restart pylontech`.

**Der Pi ist nicht erreichbar (`pylontech.local` wird nicht gefunden)**
Benutze die IP-Adresse (steht in deinem Router). Am besten gibst du dem Pi im Router eine **feste IP-Adresse**.

---

## Das Dashboard ist nicht erreichbar oder lädt nicht

1. Läuft das Programm? `sudo systemctl status pylontech --no-pager`. Grün "active (running)" ist gut. Sonst: `journalctl -u pylontech -n 40 --no-pager`.
2. **Benutze die IP-Adresse statt `pylontech.local`.** Namen mit `.local` werden unter Windows teils nur zeitweise aufgelöst. Das kann sich als "konnte nicht geladen werden" oder "Suche Ports…" zeigen.
3. Windows-Version: Hat die Firewall den Zugriff blockiert? Erlaube ihn für das private Netzwerk.
4. **Nach "Live-Abfrage" reagiert die Seite träge:** Warte, bis die 10 Minuten vorbei sind, oder `sudo systemctl restart pylontech`. Benutze die Live-Abfrage nur kurz, besonders mit mehreren Gruppen.
5. Hast du eine ältere Version? Spiele die aktuelle ein (Installationsbefehl erneut). Sie ist robuster gegen solche Aussetzer.

---

## Keine Ports in der Liste

1. Stecke den Adapter an und **lade die Seite neu** (F5).
2. Prüfe am Raspberry Pi, ob er den Adapter sieht:
   ```
   lsusb
   ls -l /dev/serial/by-id
   ```
   Bei `lsusb` muss eine Zeile mit deinem Adapter erscheinen, bei der zweiten Zeile ein Eintrag mit `usb-…`.
3. Bleibt es leer: anderen USB-Anschluss, anderes Kabel oder ein USB-Hub mit eigener Stromversorgung probieren.
4. **Mehrere gleiche Adapter** erscheinen als mehrere Zeilen, die sich nur durch die **Seriennummer** am Ende des Namens unterscheiden. Das ist richtig. Stecke die Adapter nacheinander an, dann siehst du, welcher Eintrag neu hinzukommt.

---

## Adapter ist verbunden, aber es erscheinen keine Akkus

- Hängt das Kabel am **Master** der Gruppe (nicht an einem anderen Akku)? Probe: Funktioniert dasselbe Kabel mit **BatteryView**? Schließe das Programm dort vorher, sonst ist der Port belegt.
- Ist es das **Konsolen-Kabel**, nicht das Kabel für die Kommunikation zum Wechselrichter?
- Verbindungsgeschwindigkeit: Das Programm nutzt **115200 Baud**. Das passt zum US2000C. Ältere Modelle nutzen oft eine andere Geschwindigkeit und werden derzeit nicht unterstützt.
- Läuft der Akku im Standby? Das Programm weckt ihn mit einer Leerzeile. Warte einen Moment und probiere **Jetzt auslesen**.
- Prüfe das Protokoll: `journalctl -u pylontech -n 40 --no-pager`.
- Ein **Schleifenstecker** (Loopback-Stecker) oder ein falsch gestecktes Kabel an der Konsole kann die Kommunikation verhindern. Prüfe, ob auf dem Konsolen-Port wirklich nur das Kabel zum Adapter steckt.

---

## Die Werte ändern sich kaum

Das ist im **Sparmodus** normal. Das Programm liest die Zellen nur in den Ladestand-Fenstern, die Akkus nur alle 120 Sekunden kurz und mit Cerbo außerhalb der Fenster gar nicht. Das Dashboard zeigt dann die letzten Werte. Aktuelle Werte:
- **Live vom Cerbo** (Karte im Dashboard), wenn ein Cerbo eingerichtet ist,
- **Jetzt auslesen** (einmalig alle Akkus),
- **Live-Abfrage (10 Min)** (kurz zum Zuschauen).

Das Feld **Seite aktualisieren** bestimmt nur, wie oft die Webseite neue Werte vom Programm abholt, nicht wie oft die Akkus gelesen werden.

---

## Es kommt keine E-Mail

Klicke in den Einstellungen auf **Speichern und Test-Mail senden**. Die Meldung sagt dir den Grund.

| Meldung | Bedeutung und Lösung |
|---|---|
| **Anmeldung abgelehnt** | Benutzername oder Passwort falsch. Bei **Gmail, iCloud, Yahoo** ein **App-Passwort** verwenden, bei **GMX / web.de** den Zugriff für externe Programme in den Postfach-Einstellungen erlauben. |
| **Keine Verbindung zum Server** | Servername, Port oder Verschlüsselung falsch, oder keine Internetverbindung. 465 = SSL/TLS, 587 = STARTTLS. |
| **Das Zertifikat des Mailservers wurde abgelehnt** | Die Meldung nennt den Grund. Steht dort etwas zum **Datum**, geht die **Uhr des Pi** falsch (siehe [Zeit und Datum](#zeit-und-datum)). Fehlt dem Gerät das Zertifikat des Ausstellers, kannst du dem Zertifikat **gezielt vertrauen** (siehe unten). |
| **Absender oder Empfänger abgelehnt** | Viele Anbieter erlauben nur die eigene Adresse als Absender. Trage sie im Feld Absender ein. |

**Dem Zertifikat vertrauen:** Bei einem Zertifikatsproblem zeigt das Dashboard den **Fingerabdruck** des Server-Zertifikats und den Knopf **"Ja, diesem Zertifikat vertrauen"**. Das Programm akzeptiert dann genau dieses eine Zertifikat.
Mach das nur im eigenen Heimnetz und nur, wenn es wirklich dein Mailanbieter ist. Wechselt der Anbieter sein Zertifikat, musst du es erneut bestätigen. Über "Vertrauen entfernen" nimmst du es zurück.

**Die Test-Mail kommt an, aber der Tagesbericht nicht:** Der Bericht für den Vortag entsteht nur, wenn an dem Tag **gemessen** wurde (ein Fenster erreicht oder "Jetzt auslesen"). Gab es keine Messung, gibt es keinen Bericht und keine Mail. Außerdem wird die Mail erst ab der eingestellten Uhrzeit
gesendet und pro Tag nur einmal. Schau in den Spam-Ordner.

---

## Cerbo

**MQTT liefert keine Daten:** Ist MQTT am Cerbo eingeschaltet (Dienste)? Stimmt die **Portal-ID** (Einstellungen → VRM-Onlineportal)? Erreichbar im Heimnetz? Der Test-Knopf nennt den Status.
**Modbus meldet "Register existiert nicht" oder "Unit-ID nicht gefunden":** Prüfe die Unit-ID des Batterie-Dienstes am Cerbo unter Dienste → Modbus/TCP → Verfügbare Dienste. Liefert Register 843 keinen Wert, lies den Ladestand vom Batterie-Dienst (Register 266, SOC-Teiler 10).
**Die Zellwerte sind nur in 10-mV-Schritten:** Das ist bei Modbus der Standard des Cerbo. Per MQTT sind sie millivoltgenau.

---

## Zeit und Datum

Ein Raspberry Pi hat keine eigene Uhr und holt sich die Zeit aus dem Internet. Stimmt sie nicht, gelten Zertifikate als ungültig, und der Tageswechsel für die Berichte ist falsch.
```
date
timedatectl
```
Zeigt `System clock synchronized: no`, hilft `sudo timedatectl set-ntp true`. Die Zeitzone stellst du mit `sudo timedatectl set-timezone Europe/Berlin`.

---

## Häufige Fragen

**Belastet das Auslesen die Akkus?** Der Konsolen-Anschluss ist eine eigene Schnittstelle neben CAN und RS485. Eine Messung dauert etwa eine Sekunde. Im Sparmodus liest das Programm nur selten. Eine Garantie, dass es keine Wirkung gibt, kann niemand geben. Wer sichergehen will, vergrößert die Abstände in den Einstellungen.

**Funktioniert das mit weniger oder mehr Akkus?** Mit **einer bis drei Gruppen** (drei Adapter). Mehr als drei Gruppen sind derzeit nicht vorgesehen. Pro Gruppe werden bis zu 16 Akkus erkannt.

**Und mit anderen Akku-Herstellern?** Nein. Das Programm spricht die Konsole von Pylontech an.

**Brauche ich einen Cerbo?** Nein. Er ist optional.

**Kann ich von unterwegs zugreifen?** Nur über ein **VPN** in dein Heimnetz. Das Dashboard hat keinen Passwortschutz und darf nicht direkt im Internet erreichbar sein.

**Wo liegen meine Daten?** Im Ordner `pylontech/data` auf dem Gerät. Eine Sicherung beschreibt die [Anleitung](ANLEITUNG.md#9-aktualisieren-sichern-entfernen).

**Wie aktualisiere ich?** Den Installationsbefehl aus der Anleitung noch einmal ausführen. Einstellungen und Daten bleiben erhalten.

**Ein Akku ist "Kritisch". Muss ich Angst haben?** Nein, aber ernst nehmen. Lies den Grund, siehe [Was tun bei Auffällig oder Kritisch?](WERTE-VERSTEHEN.md#was-tun-bei-auffällig-oder-kritisch).

---

## So meldest du ein Problem

Eröffne unter **Issues** einen neuen Eintrag. Die Vorlage fragt nach Version, Gerät und Protokoll. Das hilft am meisten:
- die **Version** (steht unten im Dashboard),
- das Ergebnis von `uname -m` und dein Raspberry-Pi-Modell,
- die **letzten Zeilen des Protokolls:** `journalctl -u pylontech -n 40 --no-pager`,
- was du erreichen wolltest und was stattdessen passiert ist.

**Entferne vor dem Einfügen Passwörter, E-Mail-Adressen und andere persönliche Daten.**
