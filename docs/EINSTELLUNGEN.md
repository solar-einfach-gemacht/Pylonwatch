# Alle Einstellungen erklärt

Alle Einstellungen findest du im Dashboard oben unter **Einstellungen**. Nach dem Klick auf **Speichern** gelten sie sofort. Du musst das Programm nicht neu starten.
**Die Standardwerte sind gut gewählt.** Das Einzige, was du zwingend einstellen musst, ist die **Zuordnung der USB-Adapter zu den Gruppen**.

**Inhalt**
- [USB-RS232-Verbindung](#usb-rs232-verbindung)
- [Abfrage](#abfrage)
- [Cerbo GX (optional)](#cerbo-gx-optional)
- [Bewertung und Warnungen](#bewertung-und-warnungen)
- [E-Mail-Benachrichtigung (optional)](#e-mail-benachrichtigung-optional)
- [Telegram (optional)](#telegram-optional)
- [Daten herunterladen](#daten-herunterladen)
- [Knöpfe im Dashboard](#knöpfe-im-dashboard)
- [Erweitert: die Datei settings.json](#erweitert-die-datei-settingsjson)

---

## USB-RS232-Verbindung

| Einstellung | Bedeutung |
|---|---|
| **Gruppe 1, 2, 3** | Welcher USB-Adapter hängt am Master welcher Gruppe? Pro Gruppe ein Eintrag. Nicht benutzte Gruppen auf "nicht verwenden" lassen. Jeder Adapter darf nur einer Gruppe zugeordnet sein. Auf dem Raspberry Pi wähle die Einträge `/dev/serial/by-id/…`, sie enthalten die Seriennummer des Adapters und bleiben auch nach einem Neustart richtig. Unter Windows heißen sie `COM3`, `COM4` usw. |
| **Beim Start automatisch verbinden** | Nach einem Neustart oder Stromausfall verbindet sich das Programm von selbst mit den gespeicherten Adaptern. Wird ein Adapter abgezogen, versucht es alle 60 Sekunden erneut. **Empfohlen: eingeschaltet.** |

Daneben zeigt jede Gruppe "verbunden" (grün) oder "nicht verbunden" (rot, mit dem Grund).

---

## Abfrage

Die Akkus werden über die Konsole abgefragt. Damit das die Akkus und die Leitung möglichst wenig belastet, gibt es den **Sparmodus**.

### Grundprinzip des Sparmodus
Das Programm liest die **Zellspannungen** nur in bestimmten **Ladestand-Fenstern** (zum Beispiel beim Ladeende). Außerhalb davon liest es nichts oder nur wenig. Die letzten bekannten Werte
zeigt das Dashboard weiter an (mit dem Hinweis "Stand ... Uhr"). Mit dem Knopf **Jetzt auslesen** holst du jederzeit frische Werte.

| Einstellung | Standard | Bedeutung |
|---|---|---|
| **Betriebsart** | Sparmodus | **Sparmodus (Akkus schonen):** wie oben beschrieben. **Live:** Das Programm liest dauerhaft alle Akkus aus, im Takt des Feldes "Seite aktualisieren". Nur zum Zuschauen oder für kurze Tests, mit mehreren Gruppen belastet es auch den Raspberry Pi. |
| **SOC-Fenster für Zellmessung** | `96-100;57-60;30-35` | In diesen Ladestand-Bereichen (in Prozent, mit Semikolon getrennt) werden die Zellspannungen gelesen und gespeichert. `96-100` ist das **Ladeende** und das wichtigste Fenster. `57-60` und `30-35` liefern Vergleichswerte aus der Mitte und vom unteren Bereich. Du kannst Fenster löschen oder ergänzen. |
| **Prüfintervall in Sekunden (nur SOC lesen)** | 120 | Nur wenn der Ladestand **von den Akkus selbst** kommt (kein Cerbo): So oft fragt das Programm kurz Ladestand, Spannung, Strom und Temperatur ab, um zu erkennen, ob ein Fenster erreicht ist. Das ist wenig Datenverkehr (etwa eine Sekunde pro Gruppe). Hast du einen Cerbo als Ladestand-Quelle, liest das Programm außerhalb der Fenster gar nichts per RS232. Nur wenn der Cerbo länger als 5 Minuten nicht antwortet, springt es auf diese Prüfung zurück. |
| **Messintervall in Minuten (Zellen lesen und speichern)** | 5 | Abstand zwischen zwei Messungen aller Zellen eines Akkus, solange er sich in einem Fenster befindet (normaler Takt). Gleichzeitig der Abstand der gespeicherten Zeilen. |
| **Bei SOC 100 % auf langsamen Takt umschalten nach (Minuten)** | 20 | Steht ein Akku so lange auf 100 %, wird nur noch im **langsamen Takt** gemessen. Die Zeit läuft für jeden Akku einzeln. **0 = nie umschalten.** |
| **Pro Messfenster auf langsamen Takt umschalten nach (Minuten)** | 120 | So lange wird in einem Fenster im normalen Takt gemessen, dann im langsamen Takt. Das ist die Obergrenze, falls der Akku nie 100 % erreicht (zum Beispiel Ladestopp bei 99 %). **0 = nie umschalten** (dauerhaft normaler Takt, solange der Ladestand im Fenster liegt). |
| **Langsamer Takt in Minuten (0 = gar nicht mehr messen)** | 30 | Abstand der Messungen im langsamen Takt. Damit bleibt das **Balancing** am Ladeende nachvollziehbar, ohne die Leitung zu belasten. **0 = nach dem Umschalten gar nicht mehr messen.** |

**Wann beginnt wieder der normale Takt?** Ein neuer Durchgang beginnt, sobald der Ladestand das Fenster verlässt (mit zwei Prozentpunkten Toleranz, bei `96-100` also unter 94 %) oder ein neuer Kalendertag beginnt. Dadurch gibt es auch bei einem Akku,
der tagelang voll bleibt, jeden Tag Daten.

**Beispiel mit den Standardwerten:** Ein Akku lädt von 90 auf 100 %. Bis 96 % wird nicht gemessen. Ab 96 % alle 5 Minuten. Bei 100 % noch 20 Minuten alle 5 Minuten, dann alle 30 Minuten. Er bleibt über Nacht auf 100 %: Um Mitternacht
beginnt ein neuer Durchgang (20 Minuten alle 5 Minuten, dann alle 30). Sinkt er unter 94 %, ist der Durchgang beendet. Beim nächsten Erreichen von 96 % beginnt ein neuer.

**Wie stark belastet das die Akkus?** Der Konsolen-Anschluss ist eine eigene Schnittstelle neben CAN und RS485 zum Wechselrichter. Eine Messung aller Zellen eines Akkus dauert etwa eine Sekunde Datenverkehr. Ein Abstand von 5 Minuten
ist daher sehr wenig. Eine Garantie, dass es keinerlei Wirkung gibt, kann hier niemand geben. Wer sichergehen will, vergrößert die Abstände.

---

## Cerbo GX (optional)

Hast du einen **Victron Cerbo GX**, an den die Akkus per CAN angeschlossen sind, kann er dem Programm Daten liefern. Das hat drei Vorteile: Der **Ladestand** muss nicht von den Akkus abgefragt werden, es gibt eine **Live-Karte**
im Dashboard und einen **lückenlosen Tagesverlauf** in der Auswertung. Der Cerbo kennt aber nur das **Gesamtsystem** (niedrigste und höchste Zelle über alle Akkus), nicht die einzelnen Akkus und Zellen. Die kommen weiter über die Adapter.

| Einstellung | Standard | Bedeutung |
|---|---|---|
| **SOC-Quelle (Sparmodus)** | Von den Akkus per RS232 | Woher kommt der Ladestand, der die Fenster auslöst? **Per MQTT** oder **per Modbus** vom Cerbo, oder **per RS232** von den Akkus. |
| **Zusätzlich Cerbo-Daten aufzeichnen** | Nein | Speichert den Tagesverlauf (Ladestand, Spannung, Strom, Leistung, niedrigste und höchste Zelle, Zahl der Module online). **Per MQTT** auf Millivolt genau, **per Modbus** in 10-mV-Schritten. Die Akkus werden dafür nicht belastet. |
| **Cerbo-Daten alle ... Sekunden speichern** | 60 | Abstand der gespeicherten Cerbo-Werte (10 bis 3600). |

### MQTT
Am Cerbo: **Einstellungen → Dienste → MQTT** einschalten (im LAN ohne Verschlüsselung). Die **Portal-ID** steht unter **Einstellungen → VRM-Onlineportal**. Das Programm schickt dem Cerbo alle 30 Sekunden ein "keepalive", sonst sendet der Cerbo keine Werte.

| Einstellung | Bedeutung |
|---|---|
| **Cerbo IP-Adresse (MQTT)** | Die Adresse des Cerbo im Heimnetz. |
| **MQTT-Port** | Standard 1883. |
| **Portal-ID** | Die Kennung des Cerbo (siehe oben). |
| **Batterie-Instanz** | Leer lassen. Das Programm sucht das Gerät, das Zellspannungen meldet. Nur bei mehreren Batteriemonitoren am Cerbo nötig. |
| **MQTT testen** | Prüft die gespeicherten Einstellungen. Bitte vorher speichern. |

### Modbus TCP
Am Cerbo: **Einstellungen → Dienste → Modbus/TCP** einschalten.

| Einstellung | Standard | Bedeutung |
|---|---|---|
| **Cerbo IP-Adresse (Modbus)** | | Adresse des Cerbo. |
| **Modbus-Port** | 502 | Standard. |
| **Unit-ID Batterie** | 225 | Die Kennung des Batterie-Dienstes. Bei dir kann sie anders sein: am Cerbo unter Dienste → Modbus/TCP → Verfügbare Dienste. |
| **Unit-ID System (SOC)** | 100 | 100 ist das Gesamtsystem. |
| **SOC-Register** | 843 | System-Ladestand in Prozent. |
| **SOC-Teiler** | 1 | 1 beim Register 843. Liest du den Ladestand stattdessen vom Batterie-Dienst (Register 266), setze 10. |
| **Zellwert-Teiler** | 100 | 100 = Zellspannungen in 10-mV-Schritten (Standard des Cerbo). Nur nach einem Eingriff am Cerbo 1000. |
| **Cerbo alle ... Sekunden nach dem SOC fragen** | 30 | So oft fragt das Programm den Cerbo nach dem Ladestand (5 bis 600). |
| **Modbus testen** | | Prüft die gespeicherten Einstellungen. |

---

## Bewertung und Warnungen

Hier legst du fest, ab wann das Programm warnt. Die Werte sind Erfahrungswerte für LiFePO4-Akkus, **keine Herstellerangaben**. Beobachte nach einigen Wochen, wo deine Akkus liegen, und passe sie bei Bedarf an.

| Einstellung | Standard | Bedeutung |
|---|---|---|
| **Ladeende ab SOC (%)** | 96 | Messungen ab diesem Ladestand zählen als "Ladeende". Genau dort wird die wichtigste Kennzahl (Zelldifferenz am Ladeende) gebildet. Wählst du einen höheren Wert (zum Beispiel 99), zählen weniger Messungen als Ladeende. |
| **Zelldifferenz Warnung (mV)** | 30 | Bis zu diesem Unterschied zwischen der höchsten und niedrigsten Zelle eines Akkus am Ladeende ist alles normal. Darüber gilt der Akku als auffällig. |
| **Zelldifferenz Alarm (mV)** | 80 | Ab diesem Wert gibt es einen Alarm (auch per Mail oder Telegram). Muss größer als die Warnung sein. |
| **Temperatur Warnung (°C)** | 45 | Warnung ab dieser Temperatur. Ein Hinweis ohne Warnung erscheint schon ab 40 °C (fest eingestellt). |
| **Temperatur Alarm (°C)** | 50 | Alarm ab dieser Temperatur. Laut Handbuch schaltet sich der Akku darüber zum Selbstschutz ab. |
| **Lange Teilladung ab (Tage ohne Ladeende)** | 7 | Ab so vielen Tagen ohne Ladeende zeigt das Programm einen Hinweis. Eine erhöhte Zelldifferenz beim nächsten Ladeende kann dann vom fehlenden Balancing kommen. Das gibt keinen Punktabzug. |

Warnungen bei Kälte beim Laden (unter 5 °C Warnung, unter 0 °C Alarm) sind fest eingestellt.

---

## E-Mail-Benachrichtigung (optional)

Das Programm kann Berichte und Alarme per E-Mail schicken. Es funktioniert mit jedem Anbieter, der SMTP anbietet. Lass das Feld "SMTP-Server" leer, wenn du keine E-Mails möchtest.

| Einstellung | Bedeutung |
|---|---|
| **E-Mail-Anbieter** | Auswahlliste, die Server, Port und Verschlüsselung für gängige Anbieter ausfüllt. **Das sind Vorschläge.** Stimmt etwas nicht, trage die Daten aus der Hilfe deines Anbieters (Suchbegriff: "SMTP Einstellungen") von Hand ein. Unter der Liste steht ein Hinweis zum Anbieter. |
| **SMTP-Server** | Der Postausgangsserver. |
| **Port / Verschlüsselung** | 465 = SSL/TLS, 587 = STARTTLS. Beide müssen zusammenpassen. |
| **Benutzername** | Meist die E-Mail-Adresse. |
| **Passwort** | Bei **Gmail, iCloud und Yahoo** ein **App-Passwort**, nicht das normale Passwort. Bei **GMX und web.de** muss der Zugriff für externe Programme erlaubt sein. Im Dashboard erscheint das Passwort nur als `********`. |
| **Absender** | Leer lassen = Benutzername. Manche Anbieter erlauben nur die eigene Adresse. |
| **Empfänger** | Mehrere Adressen mit Komma trennen. Darf eine andere Adresse sein. |
| **Tagesbericht per Mail senden** | Einmal täglich der Bericht für den Vortag (mit Kurzfassung). |
| **Alarme sofort per Mail senden** | Bei Alarmen (siehe unten). Mehrere Alarme innerhalb einer Minute kommen gebündelt in einer Mail. |
| **Monatsbericht am 1. des Monats per Mail senden** | Das Fazit über die Entwicklung im vergangenen Monat. |
| **Tagesbericht zusätzlich als Textdatei anhängen** | Hängt den Bericht als Datei an. |
| **Tagesbericht senden ab ... Uhr** | Frühestens ab dieser Uhrzeit geht die Tages- und Monatsmail raus (Standard 7 Uhr). |
| **Speichern und Test-Mail senden** | Speichert und sendet eine Test-Mail. Bei einem Fehler steht der Grund in Klartext dort. |

**Was gilt als Alarm?** Ein Alarmzustand des Akkus (BMS), Temperatur ab 50 °C, Laden bei unter 0 °C, eine extrem hohe Zelldifferenz (ab 120 mV), Zelldifferenz am Ladeende ab 80 mV, und ein Akku oder eine ganze Gruppe, die länger als 15 Minuten nicht antwortet.
**Warnungen** (zum Beispiel Zelldifferenz über 30 mV) lösen keine sofortige Mail aus. Sie stehen im Dashboard, in der Datei `alerts.csv` und im Tagesbericht. Dasselbe Problem eines Akkus wird pro Tag nur einmal gemeldet.

**Zertifikatsfehler?** Meldet die Test-Mail, dass das Zertifikat des Servers abgelehnt wurde, zeigt das Programm den genauen Grund (zum Beispiel falsches Datum auf dem Gerät oder ein fehlendes Stammzertifikat) und bietet an,
genau diesem Zertifikat zu vertrauen (mit Fingerabdruck). Mach das nur im eigenen Heimnetz und nur, wenn es wirklich dein Mailanbieter ist. Siehe [PROBLEME](PROBLEME.md#es-kommt-keine-e-mail).

---

## Telegram (optional)

Alarme und die tägliche Kurzfassung können auch per Telegram-Nachricht kommen.

1. In Telegram den Kontakt **@BotFather** öffnen, `/newbot` senden und den Anweisungen folgen. Du bekommst einen **Bot-Token** (eine lange Zeichenfolge).
2. Schreibe deinem neuen Bot eine beliebige Nachricht.
3. Öffne im Browser `https://api.telegram.org/botDEIN_TOKEN/getUpdates` (mit deinem Token). In der Antwort steht bei `"chat":{"id":…}` deine **Chat-ID**.
4. Trage beides im Dashboard ein: **Bot-Token** und **Chat-ID**. Lässt du sie leer, ist Telegram aus.

---

## Daten herunterladen

Unter den Einstellungen kannst du für ein beliebiges Datum die **Rohdaten (CSV)** oder den **Tagesbericht** herunterladen. Die CSV-Dateien verwenden den **Dezimalpunkt** und das Semikolon als Trennzeichen. In deutschem Excel
musst du beim Import den Punkt als Dezimaltrennzeichen angeben.

---

## Knöpfe im Dashboard

| Knopf | Wirkung |
|---|---|
| **Auswertung** | Öffnet die Seite mit allen Grafiken. |
| **Jetzt auslesen** | Liest einmalig alle Akkus komplett aus und speichert die Werte. |
| **Live-Abfrage (10 Min)** | Dauerabfrage für 10 Minuten, danach zurück in den Sparmodus. Nur zum Zuschauen. |
| **Seite aktualisieren** | Wie oft die **Webseite** neue Werte vom Programm abholt (2 Sekunden bis 5 Minuten). Das sagt **nicht**, wie oft die Akkus gelesen werden, außer im Live-Modus. |
| **Einstellungen** | Dieses Fenster. |

---

## Erweitert: die Datei settings.json

Alle Einstellungen stehen in der Datei `settings.json` im Programmordner. Es gibt ein paar Werte, die nicht im Dashboard stehen. Bearbeite die Datei nur, wenn du weißt, was du tust, und starte danach das Programm neu
(`sudo systemctl restart pylontech`).

| Name | Standard | Bedeutung |
|---|---|---|
| `WebPort` | 5000 | Port des Dashboards. |
| `DataDir` | (leer = Ordner `data` im Programmordner) | Wo die Daten gespeichert werden, zum Beispiel auf einem USB-Stick. |
| `TempInfoC` | 40 | Ab dieser Temperatur erscheint ein Hinweis. |
| `ColdWarnC` / `ColdAlarmC` | 5 / 0 | Kältewarnung beim Laden. |
| `TrendPreliminaryDays` | 28 | So viele Tage Aufzeichnung braucht ein Akku, bis die vorläufigen Regeln (Trend, dauerhaft auffällige Zelle) den Score beeinflussen. |
| `ChargeEndRecommendV` | 52.2 | Deine Wunschspannung am Ladeende für die Infokarte (Schonung). Ändert nur die Anzeige. |
