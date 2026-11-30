using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PylontechDeluxe
{
    /// <summary>
    /// Liegt als settings.json neben dem Programm. Alles Wichtige lässt sich im Dashboard (Zahnrad) ändern.
    /// </summary>
    public class Settings
    {
        // --- Verbindung ---
        // Port für Gruppe 1..3 (Windows: COM3 | Linux: /dev/serial/by-id/... oder /dev/ttyUSB0). Leer = Gruppe nicht benutzt.
        public string[] Ports { get; set; } = new string[] { "", "", "" };
        // Beim Start verbinden und bei Verbindungsverlust (USB abgezogen, Neustart des Akkus...) alle 60 s neu versuchen
        public bool AutoConnect { get; set; } = true;
        public int WebPort { get; set; } = 5000;

        // --- Abfrage ---
        // "Smart" = Akkus schonen (nur 'pwr', Zellen nur in den SOC-Fenstern) | "Live" = ständig alles abfragen
        public string PollMode { get; set; } = "Smart";

        private string _socWindows = "96-100;57-60;30-35";
        public string SocWindows { get { return _socWindows; } set { _socWindows = value; _windows = null; } }

        public int LightPollSeconds { get; set; } = 120;

        // Woher kommt der SOC, der die Messfenster auslöst?
        //   "Rs232"  = von den Akkus selbst ('pwr' alle LightPollSeconds)
        //   "Modbus" = vom Cerbo GX per Modbus TCP -> RS232 wird nur in den Fenstern bzw. per Knopf benutzt
        //   "Mqtt"   = vom Cerbo GX per MQTT (wie Modbus, nutzt aber die MQTT-Verbindung)
        public string SocSource { get; set; } = "Rs232";
        public string ModbusHost { get; set; } = "";
        public int ModbusPort { get; set; } = 502;
        public int ModbusUnitId { get; set; } = 100;        // 100 = System (com.victronenergy.system)
        public int ModbusSocRegister { get; set; } = 843;    // System: Battery SOC (uint16, in %)
        public double ModbusSocDivisor { get; set; } = 1;    // Batterie-Dienst Register 266 liefert z. B. SOC x 10 -> 10
        public int ModbusPollSeconds { get; set; } = 30;
        public int ModbusBatteryUnitId { get; set; } = 225;  // Unit-ID des Batterie-Dienstes (am Cerbo: Dienste -> Modbus/TCP -> Verfügbare Dienste)
        public int ModbusCellDivisor { get; set; } = 100;    // Zellspannungs-Register: 100 = 10-mV-Schritte (Standard), 1000 = mV (nur nach Eingriff am Cerbo)

        // --- Cerbo per MQTT (millivoltgenau: z. B. 3,276 V) ---
        // Am Cerbo einschalten: Einstellungen -> Dienste -> MQTT (Klartext im LAN). Die Portal-ID steht unter Einstellungen -> VRM-Onlineportal.
        public string MqttHost { get; set; } = "";
        public int MqttPort { get; set; } = 1883;
        public string MqttPortalId { get; set; } = "";
        public string MqttBatteryInstance { get; set; } = "";   // leer = automatisch (Gerät mit Zellspannungen)

        // --- Cerbo-Aufzeichnung (zusätzlich zu den RS232-Messungen in den SOC-Fenstern) ---
        public string CerboRecord { get; set; } = "Off";        // "Off" | "Mqtt" | "Modbus"
        public int CerboRecordSeconds { get; set; } = 60;
        public int SampleIntervalMinutes { get; set; } = 5;

        // Pro Durchgang durch ein SOC-Fenster höchstens so lange aufzeichnen. Danach Pause, bis der SOC das Fenster verlässt
        // oder ein neuer Kalendertag beginnt (so gibt es pro Tag mindestens einen Durchgang).
        // 0 = nie umschalten (dauerhaft im normalen Takt messen, solange der SOC im Fenster liegt)
        public int WindowMaxMinutes { get; set; } = 120;
        // Steht ein Akku auf 100 % SOC (Ladeende): nach so vielen Minuten bei 100 % nicht mehr aufzeichnen
        // 0 = bei 100 % nicht umschalten
        public int FullMaxMinutes { get; set; } = 20;
        // Danach (bis der SOC das Fenster verlässt oder ein neuer Tag beginnt) nur noch in diesem langsamen Takt messen.
        // So bleibt das Balancing nachvollziehbar, ohne die RS232-Leitung zu belasten. 0 = gar nicht mehr messen.
        public int SlowSampleMinutes { get; set; } = 30;

        // --- Bewertung ---
        public int HighSocThreshold { get; set; } = 96;
        public double DeltaWarnMv { get; set; } = 30;
        public double DeltaAlarmMv { get; set; } = 80;
        public double TempInfoC { get; set; } = 40;      // darüber: nur Hinweis (außerhalb des optimalen Bereichs)
        public double TempWarnC { get; set; } = 45;
        public double TempAlarmC { get; set; } = 50;     // Herstellergrenze, darüber schaltet der Akku ab
        public double ColdWarnC { get; set; } = 5;       // beim Laden darunter: Warnung
        public double ColdAlarmC { get; set; } = 0;      // beim Laden darunter: Alarm (Laden unter 0 °C schädigt die Zellen)

        // Ab so vielen Tagen ohne Ladeende (SOC >= HighSocThreshold) gilt "lange Teilladung"
        public int LongPartialChargeDays { get; set; } = 7;
        // In den ersten Tagen der Aufzeichnung beeinflussen die vorläufigen Regeln (Trend, Einzelzelle) den Score noch nicht
        public int TrendPreliminaryDays { get; set; } = 28;
        // Deine Praxisempfehlung für die Ladeende-Spannung (Infokarte, ohne Einfluss auf den Score)
        public double ChargeEndRecommendV { get; set; } = 52.2;

        // --- Speicherort (nur in der Datei änderbar). Leer = Ordner "data" neben dem Programm ---
        public string DataDir { get; set; } = "";

        // --- E-Mail-Benachrichtigung (SMTP, für jeden Anbieter) ---
        public string MailProvider { get; set; } = "";          // nur für die Auswahlliste im Dashboard
        public string MailHost { get; set; } = "";              // leer = E-Mail aus
        public int MailPort { get; set; } = 587;
        public string MailSecurity { get; set; } = "StartTls";  // "Ssl" (Port 465) | "StartTls" (Port 587)
        public string MailUser { get; set; } = "";
        public string MailPassword { get; set; } = "";
        public string MailFrom { get; set; } = "";              // leer = Benutzername
        public string MailTo { get; set; } = "";                // mehrere Empfänger mit Komma
        public bool MailSendDaily { get; set; } = true;         // Tagesbericht per Mail
        public bool MailSendAlarms { get; set; } = true;        // Alarme sofort per Mail
        public bool MailAttachReport { get; set; } = false;     // Tagesbericht zusätzlich als Anhang
        public bool MailSendMonthly { get; set; } = true;       // Monatsbericht am 1. des Monats (ab MailDailyHour)
        public int MailDailyHour { get; set; } = 7;             // Tagesbericht ab dieser Uhrzeit senden
        // SHA-256-Fingerabdruck eines Server-Zertifikats, dem der Anwender ausdrücklich vertraut (für den Fall, dass dieses Gerät das Zertifikat nicht prüfen kann)
        public string MailTrustedCertSha256 { get; set; } = "";

        // --- Optional: Telegram ---
        public string TelegramBotToken { get; set; } = "";
        public string TelegramChatId { get; set; } = "";

        // ------------------------------------------------------------------
        private List<int[]> _windows;

        private List<int[]> Windows()
        {
            if (_windows == null)
            {
                var w = new List<int[]>();
                foreach (var part in (_socWindows ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var ab = part.Trim().Split('-');
                    int a, b;
                    if (ab.Length == 2 && int.TryParse(ab[0], out a) && int.TryParse(ab[1], out b)) w.Add(new[] { Math.Min(a, b), Math.Max(a, b) });
                    else if (ab.Length == 1 && int.TryParse(ab[0], out a)) w.Add(new[] { a, a });
                }
                _windows = w;
            }
            return _windows;
        }

        public bool InSocWindow(int soc) { return Windows().Any(x => soc >= x[0] && soc <= x[1]); }

        /// <summary>Index des Fensters, in dem der SOC liegt (-1 = keines).</summary>
        public int WindowIndexOf(int soc)
        {
            var w = Windows();
            for (int i = 0; i < w.Count; i++) if (soc >= w[i][0] && soc <= w[i][1]) return i;
            return -1;
        }

        /// <summary>Liegt der SOC im Fenster Nr. idx (mit optionaler Toleranz in Prozentpunkten)?</summary>
        public bool InWindow(int idx, int soc, int margin)
        {
            var w = Windows();
            return idx >= 0 && idx < w.Count && soc >= w[idx][0] - margin && soc <= w[idx][1] + margin;
        }
        public bool WindowsValid() { return Windows().Count > 0; }

        private static readonly object _fileLock = new object();
        private static Settings _current;
        public static Settings Current
        {
            get { if (_current == null) _current = Load(); return _current; }
        }

        private static string FilePath { get { return Path.Combine(AppContext.BaseDirectory, "settings.json"); } }

        private static Settings Load()
        {
            Settings s = new Settings();
            bool exists = false;
            try
            {
                if (File.Exists(FilePath))
                {
                    exists = true;
                    s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                }
            }
            catch (Exception ex) { Console.WriteLine("settings.json: " + ex.Message); }

            s.Normalize();
            if (string.IsNullOrWhiteSpace(s.DataDir)) s.DataDir = Path.Combine(AppContext.BaseDirectory, "data");
            Directory.CreateDirectory(s.DataDir);
            if (!exists) s.Save();
            return s;
        }

        private void Normalize()
        {
            var p = new string[3];
            for (int i = 0; i < 3; i++) p[i] = (Ports != null && i < Ports.Length ? Ports[i] : "") ?? "";
            Ports = p.Select(x => x.Trim()).ToArray();
            if (SampleIntervalMinutes < 1) SampleIntervalMinutes = 1;
            if (WebPort < 1 || WebPort > 65535) WebPort = 5000;
            if (PollMode != "Smart" && PollMode != "Live") PollMode = "Smart";
        }

        public void Save()
        {
            lock (_fileLock)
            {
                try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
                catch (Exception ex) { Console.WriteLine("settings.json konnte nicht gespeichert werden: " + ex.Message); }
            }
        }

        /// <summary>Übernimmt Einstellungen aus dem Dashboard. Gibt null zurück, wenn alles ok ist, sonst eine Fehlermeldung.</summary>
        public string ApplyFromJson(string json)
        {
            Settings n;
            try { n = JsonSerializer.Deserialize<Settings>(json); }
            catch { return "Ungültige Eingabe."; }
            if (n == null) return "Keine Daten erhalten.";

            if (n.PollMode != "Smart" && n.PollMode != "Live") return "Betriebsart ungültig.";
            if (n.SampleIntervalMinutes < 1 || n.SampleIntervalMinutes > 60) return "Messintervall: 1 bis 60 Minuten.";
            if (n.WindowMaxMinutes != 0 && (n.WindowMaxMinutes < 10 || n.WindowMaxMinutes > 600)) return "Pro Messfenster: 0 (nie umschalten) oder 10 bis 600 Minuten.";
            if (n.FullMaxMinutes != 0 && (n.FullMaxMinutes < 5 || n.FullMaxMinutes > 240)) return "Bei SOC 100 %: 0 (nie umschalten) oder 5 bis 240 Minuten.";
            if (n.SlowSampleMinutes != 0 && (n.SlowSampleMinutes < 10 || n.SlowSampleMinutes > 240)) return "Langsamer Takt: 0 (aus) oder 10 bis 240 Minuten.";
            if (n.SocSource != "Rs232" && n.SocSource != "Modbus" && n.SocSource != "Mqtt") return "SOC-Quelle ungültig.";
            if (n.CerboRecord != "Off" && n.CerboRecord != "Mqtt" && n.CerboRecord != "Modbus") return "Aufzeichnungsart ungültig.";
            if ((n.SocSource == "Modbus" || n.CerboRecord == "Modbus") && string.IsNullOrWhiteSpace(n.ModbusHost)) return "Bitte die IP-Adresse des Cerbo GX (Modbus) eintragen.";
            if ((n.SocSource == "Mqtt" || n.CerboRecord == "Mqtt") && (string.IsNullOrWhiteSpace(n.MqttHost) || string.IsNullOrWhiteSpace(n.MqttPortalId)))
                return "Für MQTT werden die IP-Adresse des Cerbo und die Portal-ID benötigt.";
            if (n.MqttPort < 1 || n.MqttPort > 65535) return "MQTT-Port ungültig.";
            if (n.ModbusBatteryUnitId < 0 || n.ModbusBatteryUnitId > 247) return "Unit-ID des Batterie-Dienstes: 0 bis 247.";
            if (n.ModbusCellDivisor != 100 && n.ModbusCellDivisor != 1000) return "Zellspannungs-Teiler: 100 oder 1000.";
            if (n.CerboRecordSeconds < 10 || n.CerboRecordSeconds > 3600) return "Aufzeichnungsintervall: 10 bis 3600 Sekunden.";
            if (!string.IsNullOrWhiteSpace(n.MailHost))
            {
                if (n.MailPort < 1 || n.MailPort > 65535) return "E-Mail: Port ungültig.";
                if (n.MailSecurity != "Ssl" && n.MailSecurity != "StartTls") return "E-Mail: Verschlüsselung ungültig.";
                if (string.IsNullOrWhiteSpace(n.MailTo) || !n.MailTo.Contains("@")) return "E-Mail: Bitte mindestens eine Empfängeradresse eintragen.";
                if (n.MailDailyHour < 0 || n.MailDailyHour > 23) return "E-Mail: Uhrzeit 0 bis 23.";
            }
            if (n.ModbusPort < 1 || n.ModbusPort > 65535) return "Modbus-Port ungültig.";
            if (n.ModbusUnitId < 0 || n.ModbusUnitId > 247) return "Modbus Unit-ID: 0 bis 247.";
            if (n.ModbusSocRegister < 0 || n.ModbusSocRegister > 65535) return "Modbus-Register ungültig.";
            if (n.ModbusSocDivisor <= 0) return "Skalierung muss größer als 0 sein.";
            if (n.ModbusPollSeconds < 5 || n.ModbusPollSeconds > 600) return "Modbus-Intervall: 5 bis 600 Sekunden.";
            if (n.LightPollSeconds < 30 || n.LightPollSeconds > 3600) return "Prüfintervall: 30 bis 3600 Sekunden.";
            if (n.HighSocThreshold < 50 || n.HighSocThreshold > 100) return "Ladeende-SOC: 50 bis 100 %.";
            if (n.DeltaWarnMv <= 0 || n.DeltaAlarmMv <= n.DeltaWarnMv) return "Der Alarmwert muss größer als der Warnwert sein.";
            if (n.TempWarnC < 20 || n.TempWarnC > 80) return "Temperatur-Warnwert: 20 bis 80 °C.";
            if (n.TempAlarmC <= n.TempWarnC || n.TempAlarmC > 90) return "Temperatur-Alarm muss höher als die Warnung sein (max. 90 °C).";
            if (n.LongPartialChargeDays < 2 || n.LongPartialChargeDays > 60) return "Lange Teilladung: 2 bis 60 Tage.";
            if (!new Settings { SocWindows = n.SocWindows }.WindowsValid()) return "SOC-Fenster ungültig. Beispiel: 96-100;57-60;30-35";

            n.Normalize();
            var used = n.Ports.Where(p => p.Length > 0).ToList();
            if (used.Count != used.Distinct().Count()) return "Jeder Port darf nur einer Gruppe zugeordnet sein.";

            Ports = n.Ports;
            AutoConnect = n.AutoConnect;
            PollMode = n.PollMode;
            SocWindows = n.SocWindows;
            LightPollSeconds = n.LightPollSeconds;
            WindowMaxMinutes = n.WindowMaxMinutes;
            FullMaxMinutes = n.FullMaxMinutes;
            SlowSampleMinutes = n.SlowSampleMinutes;
            SocSource = n.SocSource;
            ModbusHost = (n.ModbusHost ?? "").Trim();
            ModbusPort = n.ModbusPort;
            ModbusUnitId = n.ModbusUnitId;
            ModbusSocRegister = n.ModbusSocRegister;
            ModbusSocDivisor = n.ModbusSocDivisor;
            ModbusPollSeconds = n.ModbusPollSeconds;
            ModbusBatteryUnitId = n.ModbusBatteryUnitId;
            ModbusCellDivisor = n.ModbusCellDivisor;
            MqttHost = (n.MqttHost ?? "").Trim();
            MqttPort = n.MqttPort;
            MqttPortalId = (n.MqttPortalId ?? "").Trim();
            MqttBatteryInstance = (n.MqttBatteryInstance ?? "").Trim();
            CerboRecord = n.CerboRecord;
            CerboRecordSeconds = n.CerboRecordSeconds;
            SampleIntervalMinutes = n.SampleIntervalMinutes;
            HighSocThreshold = n.HighSocThreshold;
            DeltaWarnMv = n.DeltaWarnMv;
            DeltaAlarmMv = n.DeltaAlarmMv;
            TempWarnC = n.TempWarnC;
            TempAlarmC = n.TempAlarmC;
            LongPartialChargeDays = n.LongPartialChargeDays;
            MailProvider = n.MailProvider ?? "";
            MailHost = (n.MailHost ?? "").Trim();
            MailPort = n.MailPort;
            MailSecurity = n.MailSecurity;
            MailUser = (n.MailUser ?? "").Trim();
            if (n.MailPassword != "********") MailPassword = n.MailPassword ?? "";   // "********" = unverändert lassen
            MailFrom = (n.MailFrom ?? "").Trim();
            MailTo = (n.MailTo ?? "").Trim();
            MailSendDaily = n.MailSendDaily;
            MailSendAlarms = n.MailSendAlarms;
            MailAttachReport = n.MailAttachReport;
            MailSendMonthly = n.MailSendMonthly;
            MailDailyHour = n.MailDailyHour;
            MailTrustedCertSha256 = (n.MailTrustedCertSha256 ?? "").Replace(":", "").Replace(" ", "").Trim();
            TelegramChatId = (n.TelegramChatId ?? "").Trim();
            if (n.TelegramBotToken != "********") TelegramBotToken = (n.TelegramBotToken ?? "").Trim(); // "********" = unverändert lassen
            Save();
            return null;
        }
    }
}
