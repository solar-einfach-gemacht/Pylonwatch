# Änderungen

## 1.0.0
Erste öffentliche Version.

- Auslesen mehrerer Pylontech-Gruppen über je einen USB-RS232-Adapter, Zuordnung im Dashboard, automatisches Verbinden nach Neustart.
- **Sparmodus:** Zellmessung nur in einstellbaren Ladestand-Fenstern, normaler und langsamer Takt, Aufzeichnung als CSV.
- **Bewertung:** Score pro Akku, Einstufung (Gut, Beobachten, Auffällig, Kritisch), Infokarten (Ladeende-Spannung, Zeit seit dem letzten Ladeende).
- **Berichte:** Tagesbericht und Monatsbericht mit Kurzfassung und Fazit, Auswertungsseite mit Grafiken (Übersicht, Verlauf, Akku-Detail, Ladeende, SOC-Streuung, Tagesverlauf, Monate).
- **Benachrichtigung:** E-Mail (jeder Anbieter, mit Test-Mail) und Telegram.
- **Victron Cerbo GX (optional):** Ladestand per MQTT oder Modbus TCP, Live-Karte, lückenloser Tagesverlauf.
- Installation und Update per Einzeiler auf dem Raspberry Pi und anderen Linux-Rechnern, Pakete für Windows, Raspberry Pi (32 und 64 Bit) und Linux.
