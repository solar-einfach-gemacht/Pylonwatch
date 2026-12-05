# Bewertungsregeln (Kurzfassung)

PylonWatch bewertet jeden Akku automatisch auf einer Skala von **0 bis 100 Punkten**. Die Regeln basieren auf Erfahrungswerten für LiFePO4-Akkus und sind keine Herstellerangaben. Sie ersetzen keine Kapazitätsmessung.

## Einstufung

| Score | Bewertung | Empfehlung |
|---|---|---|
| 85 – 100 | **Gut** | Nichts zu tun |
| 70 – 84 | **Beobachten** | Weiter beobachten |
| 50 – 69 | **Auffällig** | Weiter beobachten und merken |
| unter 50 | **Kritisch** | Hersteller oder Händler kontaktieren (vorher Historie/Log mit BatteryView o. Ä. auslesen) |

## Wie die Punkte berechnet werden

Jeder Akku startet bei **100 Punkten**. Bei Auffälligkeiten werden Punkte abgezogen:

| Kriterium | Regel | Punktabzug |
|---|---|---|
| **Zelldifferenz am Ladeende** *(Median der letzten 7 Tage, ab 96 % SOC)* | Bis 30 mV: normal.<br>Über 30 mV: Warnung.<br>Ab 80 mV: Alarm. | Ab 30 mV steigend (5 bis max. 60 Punkte) |
| **Vergleich mit den anderen Akkus** *(ab 3 Akkus)* | Mindestens 1,8-mal schlechter als der Median aller Akkus **und** mindestens 15 mV darüber. | −10 Punkte |
| **Temperatur** *(letzte 3 Tage)* | Über 40 °C: nur Hinweis.<br>Ab 45 °C: Warnung.<br>Ab 50 °C: Alarm (Abschaltgrenze). | 0 / −5 / −15 Punkte |
| **Kälte beim Laden** *(letzte 3 Tage)* | Unter 5 °C: Warnung.<br>Unter 0 °C: Alarm (Zellschädigung möglich). | −5 / −15 Punkte |
| **BMS-Alarmzustände** | Akku meldet am letzten Tag eigene Alarmzustände (Spannung, Strom oder Temperatur). | −10 Punkte |
| **Trend** *(vorläufig, zählt erst nach 28 Tagen Aufzeichnung)* | Zelldifferenz steigt gegenüber dem Vormonat um mind. 10 mV **und** 30 %. | Bis −20 Punkte |
| **Dauerhaft auffällige Einzelzelle** *(vorläufig, zählt erst nach 28 Tagen)* | Dieselbe Zelle weicht an mind. 2 der letzten 3 Tage stark (≥ 20 mV) ab – zu hoch und zu tief zählen gleich. | −10 Punkte |

## Was bewusst NICHT bewertet wird

- **SOH (State of Health):** Wird nur angezeigt, da die Angabe des BMS oft ungenau ist.
- **Ladeende-Spannung:** Erscheint als reine Infokarte (Praxisempfehlung standardmäßig 52,2 V).
- **Tage seit dem letzten Ladeende:** Erscheint als Infokarte und Hinweis bei langer Teilladung (ab 7 Tagen), zieht aber keine Punkte ab.

Ausführliche Erklärungen mit Beispielen stehen in [WERTE-VERSTEHEN](docs/WERTE-VERSTEHEN.md).
