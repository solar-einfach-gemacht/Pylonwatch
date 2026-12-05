# Die Werte verstehen

Diese Seite erklärt in einfachen Worten, was du im Dashboard, in den Berichten und in der Auswertung siehst, und was du tun kannst, wenn etwas auffällig ist.

**Das Wichtigste vorab:** Du musst nicht jede Zahl verstehen. Schau auf zwei Dinge:
1. Steht oben in der **Kurzfassung** des Tagesberichts "Alle Akkus sind unauffällig"? Dann ist alles gut.
2. Wenn nicht: Die betroffenen Akkus stehen dort mit Namen, und der Grund steht darunter unter **Auffälligkeiten**, mit einer Empfehlung.

**Inhalt**
- [Grundbegriffe](#grundbegriffe)
- [Das Dashboard lesen](#das-dashboard-lesen)
- [Wie der Score entsteht](#wie-der-score-entsteht)
- [Den Tagesbericht lesen](#den-tagesbericht-lesen)
- [Den Monatsbericht lesen](#den-monatsbericht-lesen)
- [Die Auswertungsseite](#die-auswertungsseite)
- [Was ist normal?](#was-ist-normal)
- [Was tun bei Auffällig oder Kritisch?](#was-tun-bei-auffällig-oder-kritisch)
- [Grenzen: was das Programm nicht kann](#grenzen-was-das-programm-nicht-kann)

---

## Grundbegriffe

| Begriff | Erklärung |
|---|---|
| **Zelle** | Ein Pylontech US2000C besteht aus 15 einzelnen Zellen, die in Reihe geschaltet sind. Jede Zelle hat eine eigene Spannung (bei voller Ladung etwa 3,4 bis 3,5 Volt). |
| **Millivolt (mV)** | Ein tausendstel Volt. 20 mV sind 0,02 Volt. |
| **Zelldifferenz (Drift)** | Der Unterschied zwischen der **höchsten** und der **niedrigsten** Zelle eines Akkus, in mV. Je kleiner, desto gleichmäßiger sind die Zellen. Das ist die wichtigste Kennzahl dieses Programms. |
| **SOC (Ladestand)** | Wie voll der Akku ist, in Prozent. Der Akku schätzt das selbst. |
| **SOH (Gesundheit)** | Eine Angabe des Akkus, wie "gesund" er ist (100 % = wie neu). Sie kann täuschen und wird vom Programm **nur angezeigt, nicht bewertet**. |
| **Ladeende** | Der Zustand, wenn der Akku (fast) voll ist. Hier zeigen sich Unterschiede zwischen den Zellen am deutlichsten. |
| **Balancing** | Der Akku gleicht am Ladeende die Zellen aneinander an, indem er Energie aus den volleren Zellen abführt. Bleibt ein Akku lange unvollständig geladen, kommt das Balancing zu kurz, und die Zellen laufen auseinander. |
| **Master / Gruppe** | Bei mehreren Akkus ist einer der Master. Über ihn werden die anderen der Gruppe abgefragt. Bei einem LV-Hub mit drei Gruppen gibt es drei Master. |
| **Median** | Der mittlere Wert einer Reihe. Er ist unempfindlicher gegen einzelne Ausreißer als der Durchschnitt. |
| **Score** | Eine Note von 0 bis 100, die das Programm für jeden Akku aus seinen Werten berechnet. |

---

## Das Dashboard lesen

### Die blaue Zusammenfassung oben
- **System SOH:** Durchschnitt der SOH-Werte aller Akkus (nur Information).
- **System SOC:** Durchschnitt des Ladestands.
- **System Spannung:** Durchschnittliche Spannung der Akkus.
- **Gesamtstrom:** Summe aller Ströme. **Plus = lädt, Minus = entlädt.**
- **Aktive Akkus:** Wie viele Akkus antworten.
- **System Drift:** Der größte Unterschied zwischen der höchsten und niedrigsten Zelle über **alle** Akkus. Er ist nicht mit der Zelldifferenz **eines** Akkus vergleichbar und deshalb meist größer.

Darunter steht, **wann die Akkudaten zuletzt per RS232 gelesen wurden**. Im Sparmodus ist das nicht ständig. Aktuelle Werte holst du mit **Jetzt auslesen**.

### Live vom Cerbo (nur mit Cerbo)
Aktuelle Werte des **Gesamtsystems**, alle 5 Sekunden aktualisiert: Ladestand, Spannung, Strom (mit "lädt" oder "entlädt"), Leistung, niedrigste und höchste Zelle, Zelldifferenz und Module online.

### Zustandsbewertung
- **Infokarten:** Die **Ladeende-Spannung** (grün, wenn sie unter deiner Wunschspannung liegt) und **wie lange das letzte Ladeende her ist**. Beide haben keinen Einfluss auf den Score. Bei langer Teilladung steht dort ein Hinweis.
- **Letzte Warnungen:** die jüngsten Meldungen, rot = Alarm, gelb = Warnung.
- **Tabelle:** pro Akku der **Score**, die **Bewertung**, die **Zelldifferenz am Ladeende**, der **Trend** (steigend, stabil, fallend), die **Auffälligkeiten** und eine **Empfehlung**.

### Die Akku-Karten
Pro Akku eine Karte, nach Gruppen sortiert. **G1-3** heißt Gruppe 1, Akku 3.
- Oben der **Status**: LÄDT, ENTLÄDT oder STANDBY, daneben der Ladestand.
- **Spannung, Strom, Temperatur** (Akku-Elektronik und Zellen) und **Zell-Drift**.
- Ein roter Balken "ALARM" erscheint, wenn der Akku selbst einen Alarmzustand meldet.

**Klick auf eine Karte** öffnet die Einzelansicht mit allen 15 Zellen. Die Farben zeigen den Abstand zur niedrigsten Zelle:
- **Grün:** unter 15 mV Abstand
- **Gelb:** 15 bis 30 mV
- **Rot:** 30 mV oder mehr

Darunter siehst du die Bewertung des Akkus und eine **Verlaufskurve** der Zelldifferenz der letzten 90 Tage.

---

## Wie der Score entsteht

Jeder Akku startet bei **100 Punkten**. Es gibt Abzüge, wenn Werte auffällig sind.

| Was wird geprüft | Regel |
|---|---|
| **Zelldifferenz am Ladeende** (typischer Wert der letzten 7 Tage) | Bis 30 mV: kein Abzug. Darüber Abzug, der bis 80 mV deutlich ansteigt. Ab 80 mV Alarm. |
| **Vergleich mit den anderen Akkus** | Ist ein Akku deutlich schlechter als der Durchschnitt aller Akkus, gibt es einen Abzug. |
| **Temperatur** | Hinweis über 40 °C, Warnung ab 45 °C, Alarm ab 50 °C. Dazu Kälte beim Laden (unter 5 °C Warnung, unter 0 °C Alarm). |
| **Alarmzustände des Akkus** | Abzug, wenn der Akku selbst Alarme meldet. |
| **Trend** *(vorläufig)* | Steigt die Zelldifferenz im Vergleich zum Vormonat deutlich (mindestens 10 mV und 30 %)? Zeigt das Programm an, beeinflusst den Score aber erst nach 28 Tagen Aufzeichnung. |
| **Dauerhaft auffällige Zelle** *(vorläufig)* | Weicht dieselbe Zelle an mehreren Tagen um mindestens 20 mV ab (zu hoch und zu tief zählen gleich)? Gleiche Behandlung wie beim Trend. |

**Nicht** bewertet werden: der **SOH** (kann täuschen), die **Ladeende-Spannung** und die **Zeit seit dem letzten Ladeende**. Sie erscheinen nur als Information.

**Die Einstufung:**

| Score | Bewertung | Empfehlung des Programms |
|---|---|---|
| 85 bis 100 | **Gut** | nichts zu tun |
| 70 bis 84 | **Beobachten** | weiter beobachten |
| 50 bis 69 | **Auffällig** | weiter beobachten und merken |
| unter 50 | **Kritisch** | Hersteller oder Händler kontaktieren, vorher die Historie des Akkus mit BatteryView o. Ä. auslesen |

Die Regeln und Grenzwerte sind **Erfahrungswerte** für LiFePO4-Akkus und keine Herstellerangaben. Eine Kurzfassung steht in [BEWERTUNG](../BEWERTUNG.md).

---

## Den Tagesbericht lesen

Der Bericht entsteht jeden Tag nach Mitternacht für den Vortag und kann per Mail kommen. Du findest ihn auch im Dashboard (**Tagesbericht heute** und **Letzter Tagesbericht**) und in der Auswertung unter **Berichte**.
Der Bericht "heute" ist ein **Zwischenstand** des laufenden Tages.

**Aufbau**
1. **Kopf:** Datum, Zahl der Akkus, Messintervall.
2. **KURZFASSUNG:** das Wichtigste in normalen Sätzen. Ergebnis (unauffällig oder welche Akkus Aufmerksamkeit brauchen), ob das Ladeende erreicht wurde, größte Zelldifferenz, höchste Temperatur.
3. **Tabelle** mit einer Zeile pro Akku (Erklärung der Spalten unten).
4. **INFO:** Ladeende-Spannung und wie lange das letzte Ladeende her ist.
5. **AUFFÄLLIGKEITEN** (nur wenn es welche gibt) mit Grund und Empfehlung. **HINWEISE** sind reine Informationen ohne Bewertung.
6. **So liest du die Tabelle:** Erklärung der Spalten am Ende jedes Berichts.

**Die Spalten der Tabelle**

| Spalte | Bedeutung |
|---|---|
| **Akku** | G1-3 = Gruppe 1, Akku 3 |
| **Messg** | Anzahl der Messungen in diesem Zeitraum |
| **Delta med/max** | Zelldifferenz in mV über **alle** Messungen: links der typische Wert, rechts der höchste |
| **Delta Ladeende med/max** | Dasselbe, aber nur bei vollem Akku. **Der wichtigste Wert.** Ein Strich heißt: in diesem Zeitraum nicht voll geworden (das ist kein Fehler). Normal sind Werte bis 30 mV. |
| **Delta Ruhe** | Typische Zelldifferenz, wenn kaum Strom fließt (bis 1 A) |
| **Ausreißer-Zelle** | Die Zelle, die am stärksten vom Durchschnitt abweicht. Plus = zu hoch, Minus = zu tief, in mV. Unter etwa 15 mV ist das normal. |
| **SOC min-max** | In welchem Ladestand-Bereich gemessen wurde |
| **Temp max** | Höchste Temperatur in °C |
| **Score / Bewertung** | Note von 0 bis 100 und die Einstufung |

**Beispiel für eine Kurzfassung:**
> - Ergebnis: Alle 18 Akkus sind unauffällig (Bewertung Gut). Du musst nichts tun.
> - Ladeende: 18 von 18 Akkus wurden voll. Typische Zelldifferenz dort 12 mV, höchste Spitze 56 mV (G1-1). Normal sind Werte bis 30 mV.
> - Größte Zelldifferenz aller Messungen: 56 mV bei G1-1. Außerhalb des Ladeendes sagt dieser Wert wenig über den Zustand aus.
> - Höchste Temperatur: 22 °C (Warnung ab 45 °C).

**Spitzen sind nicht dasselbe wie der typische Wert.** Der Score nutzt den typischen Wert (Median). Einzelne Spitzen, zum Beispiel 56 mV, kommen beim Übergang ins Balancing vor und sind kein Grund zur Sorge. Auffällig wird es, wenn ein Akku
**über Tage oder Wochen immer wieder** hohe Spitzen oder einen steigenden typischen Wert hat. Der Monatsbericht zeigt das.

---

## Den Monatsbericht lesen

Er entsteht am **1. des Monats** für den Vormonat und kann per Mail kommen. Du findest ihn auch in der Auswertung unter **Monate**.

- **FAZIT:** Sätze, die das Programm aus Regeln zusammenstellt: Wie viele Akkus Gut sind, welche sich gegenüber dem Vormonat verschlechtert oder verbessert haben (ab 5 mV Unterschied), ob ein Akku **seit drei Monaten schlechter** wird,
  Akkus mit häufigen Spitzen, dauerhaft auffällige Zellen, Temperatur, Ladeende und Ladeende-Spannung.
- **Tabelle AKKUS:** Ladeende-Tage, typische Zelldifferenz am Ladeende, Wert des Vormonats, Änderung, höchste Spitze, Tage mit Spitzen ab 50 mV, auffällige Zelle, Temperatur, Score.

Das Fazit ist eine **Orientierung**. Es zeigt dir, **ob ein Akku über die Monate schlechter wird**, und das ist der eigentliche Zweck des Programms.

---

## Die Auswertungsseite

Der Knopf **Auswertung** im Dashboard öffnet eine Seite mit Grafiken (sie braucht kein Internet):

| Reiter | Was du siehst |
|---|---|
| **Übersicht** | Eine Farbtafel mit allen Akkus und Tagen. Jedes Kästchen ist ein Tag, die Farbe zeigt die Zelldifferenz am Ladeende (grün = gut, rot = hoch, grau = kein Ladeende oder keine Daten). Mit der Maus über ein Kästchen fahren zeigt Einzelheiten. |
| **Verlauf** | Kurven der Zelldifferenz über die Zeit, für alle Akkus oder einen einzelnen, mit deinen Grenzwerten. Entscheidend ist, ob eine Kurve über Wochen **langsam ansteigt**. |
| **Akku-Detail** | Die 15 Zellen eines Akkus beim letzten Ladeende als Balken (Abweichung vom Mittelwert). Der schwarze Strich zeigt dieselbe Zelle von vor mindestens 25 Tagen. |
| **Ladeende** | Die Ladeende-Spannung je Tag und welche Tage ein Ladeende hatten. |
| **SOC-Streuung** | Wie weit die Ladestände der Akkus einer Gruppe auseinanderliegen. Kleine Unterschiede beim Entladen sind üblich und gleichen sich nach einer Volladung wieder aus. |
| **Tagesverlauf (Cerbo)** | Nur mit Cerbo-Aufzeichnung: Ladestand, Spannung, Leistung, niedrigste und höchste Zelle und Zelldifferenz des Gesamtsystems über den Tag. |
| **Monate** | Die Entwicklung der Zelldifferenz je Akku über die Monate, die Monatsberichte. |
| **Berichte** | Alle Tagesberichte zum Lesen, Herunterladen und Drucken (als PDF über den Druckdialog des Browsers). |

---

## Was ist normal?

Die folgenden Werte sind **Erfahrungswerte**, keine Herstellerangaben:

- **Zelldifferenz am Ladeende:** Innerhalb eines Pylontech-Akkus sollten es höchstens etwa **30 mV** sein. Darüber ist es auffällig. Dort **balanciert** der Akku. Alarm ab 80 mV.
- **Zelldifferenz mitten im Ladebereich:** Bei LiFePO4 ist die Spannungskurve in der Mitte sehr flach, die Zellen liegen dort normalerweise eng beieinander (oft nur wenige mV). Diese Werte bewertet das Programm bewusst nicht.
- **Zelldifferenz beim Entladen:** Sie kann nach dem Ladeende wieder etwas anwachsen. Wichtig ist, dass sie nach dem nächsten Ladeende wieder kleiner wird.
- **Unterschied im Ladestand zwischen Akkus:** In Foren werden bei Systemen mit mehreren Akkus oft Unterschiede von **7 bis 10 Prozentpunkten** berichtet, auch bei gleichen Spannungen. Das gleicht sich oft nach einer Volladung aus. Ältere Akkus und unterschiedliche Firmware
  können es verstärken. Ein sehr großer Unterschied (zum Beispiel 70 % gegen 21 %) ist dagegen auffällig und ein Fall für den Händler.
- **Temperatur:** Der Hersteller gibt als Betriebsbereich −10 bis 50 °C an, geladen werden darf nur zwischen 0 und 50 °C. Optimal ist laut Handbuch ein mittlerer Bereich (je nach Ausgabe 0 bis 50 °C oder 10 bis 40 °C).
- **Ladeende-Spannung:** Der Entwickler lädt bis etwa **52,2 V** (3,48 V pro Zelle), weil er die Erfahrung gemacht hat, dass das die Zellen schont und kaum Kapazität kostet, und dass nach langer Teilladung schon ab 52,4 V einzelne Zellen
  davonlaufen können. Das **Datenblatt** nennt für den US2000C einen Ladespannungsbereich von 52,5 bis 53,5 V. Stelle dein System nach den Angaben deines Herstellers ein. Die Infokarte zeigt dir nur, wo du liegst.

---

## Was tun bei Auffällig oder Kritisch?

**Auffällig (Score 50 bis 69):**
1. Lies im Dashboard oder im Bericht den **Grund** unter Auffälligkeiten.
2. **Weiter beobachten und aufschreiben.** Schau nach ein bis zwei Wochen, ob sich der Wert verbessert (zum Beispiel nach einer Volladung) oder verschlechtert.
3. Prüfe, ob der Akku **lange nicht voll** war (Infokarte "Letztes Ladeende"). Eine erhöhte Zelldifferenz nach langer Teilladung kann vom fehlenden Balancing kommen. Lade die Akkus einmal voll und schau, ob sie sich wieder angleichen.

**Kritisch (Score unter 50) oder Alarm:**
1. Lies den Grund. Bei Temperatur- oder Alarmzuständen schau nach der Ursache (Lüftung, Belastung, Verkabelung).
2. **Lies die Historie des Akkus aus** (Log und Statistik), zum Beispiel mit BatteryView oder einem anderen Auslese-Programm.
3. **Kontaktiere Hersteller oder Händler** und schicke Berichte, Verlaufsgrafik und die Historie mit.
4. Bei starken Abweichungen oder Alarmen schalte nicht dauerhaft weiter, sondern lass das System prüfen.

---

## Grenzen: was das Programm nicht kann

- **Es misst keine Kapazität.** Der Ladestand ist selbst eine Schätzung des Akkus. Eine genaue Angabe in kWh oder Ah lässt sich daraus nicht ableiten. Nur ein Messzyklus mit externem Energiezähler zeigt die nutzbare Kapazität.
- **Der SOH wird nicht bewertet,** weil er täuschen kann.
- **Der Score ist eine Orientierung.** Er beruht auf Faustregeln, die an eigene Erfahrungswerte angelehnt sind. Prüfe nach einigen Wochen, wo deine Akkus liegen. Ein Akku mit 100 Punkten ist nicht garantiert fehlerfrei, und ein Akku mit weniger Punkten muss nicht defekt sein.
- **Der Trend braucht Zeit.** Er wird erst nach etwa zwei Wochen aussagekräftig, und die vorläufigen Regeln beeinflussen den Score erst nach 28 Tagen.
- **Der Cerbo liefert nur das Gesamtsystem.** Einzelne Akkus und Zellen sieht man nur über die RS232-Messungen.
