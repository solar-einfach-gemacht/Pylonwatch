using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PylontechDeluxe
{
    /// <summary>Datenlieferanten für die Auswertungsseite (/auswertung).</summary>
    public static class AnalysisApi
    {
        private static string Json(object o) { return JsonSerializer.Serialize(o); }

        // Alle Tageszusammenfassungen der letzten Tage (inkl. heute)
        public static string Summaries(int days)
        {
            days = Math.Max(1, Math.Min(days, 365));
            var list = DailyAnalyzer.LoadHistory(DateTime.Today, days);
            list.AddRange(DailyAnalyzer.Analyze(DateTime.Today));
            return Json(list.OrderBy(s => s.Date, StringComparer.Ordinal).ThenBy(s => s.Uid).ToList());
        }

        // Zellspannungen eines Akkus beim letzten Ladeende, plus ein früheres zum Vergleich (mind. 25 Tage älter)
        public static string Cells(int uid)
        {
            int thr = Settings.Current.HighSocThreshold;
            Sample cur = null, old = null;
            DateTime curDate = DateTime.MinValue;
            for (int back = 0; back <= 150; back++)
            {
                DateTime d = DateTime.Today.AddDays(-back);
                if (!File.Exists(DataRecorder.SamplePath(d))) continue;
                var smp = DailyAnalyzer.ReadSamples(d)
                    .Where(s => s.Group * 100 + s.Id == uid && s.Soc >= thr && s.Cells.Count(c => c > 0) >= 4).ToList();
                if (smp.Count == 0) continue;
                var pick = smp.OrderByDescending(s => s.DeltaMv).First();   // die Messung mit der größten Streuung des Tages
                if (cur == null) { cur = pick; curDate = d; }
                else if ((curDate - d).Days >= 25) { old = pick; break; }
            }
            Func<Sample, object> obj = s => s == null ? null : (object)new
            {
                Time = s.Time.ToString("yyyy-MM-dd HH:mm"),
                Soc = s.Soc,
                Delta = s.DeltaMv,
                Cells = s.Cells.Take(15).Select(c => Math.Round(c, 3)).ToArray()
            };
            return Json(new { Current = obj(cur), Earlier = obj(old) });
        }

        // Unterschied zwischen dem höchsten und niedrigsten SOC innerhalb einer Gruppe
        public static string SocSpread(int days)
        {
            days = Math.Max(1, Math.Min(days, 60));
            var pts = new List<object>();
            for (int back = days - 1; back >= 0; back--)
            {
                DateTime d = DateTime.Today.AddDays(-back);
                if (!File.Exists(DataRecorder.SamplePath(d))) continue;
                foreach (var g in DailyAnalyzer.ReadSamples(d).GroupBy(s => new { s.Time, s.Group }))
                {
                    var l = g.ToList();
                    if (l.Count < 2) continue;
                    int mn = l.Min(s => s.Soc), mx = l.Max(s => s.Soc);
                    pts.Add(new { T = g.Key.Time.ToString("yyyy-MM-dd HH:mm:ss"), G = g.Key.Group, Spread = mx - mn, Min = mn, Max = mx });
                }
            }
            return Json(pts);
        }

        // Lückenloser Tagesverlauf aus der Cerbo-Aufzeichnung
        public static string Cerbo(DateTime day)
        {
            string path = CerboRecorder.PathFor(day);
            if (!File.Exists(path)) return Json(new { Exists = false, Rows = new object[0] });
            var rows = new List<object[]>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string line = sr.ReadLine();
                while ((line = sr.ReadLine()) != null)
                {
                    var p = line.Split(';');
                    if (p.Length < 10) continue;
                    var r = new object[10];
                    r[0] = p[0];
                    for (int i = 1; i < 10; i++)
                    {
                        double v;
                        r[i] = p[i].Length > 0 && double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? (object)v : null;
                    }
                    rows.Add(r);
                }
            }
            return Json(new { Exists = true, Rows = rows });
        }

        public static string Months()
        {
            var stats = MonthlyAnalyzer.AllStats(true);
            return Json(new { Months = stats.Select(s => s.Month).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList(), Stats = stats, Current = DateTime.Today.ToString("yyyy-MM") });
        }

        public static string ReportList()
        {
            var l = new List<string>();
            if (Directory.Exists(DailyAnalyzer.ReportDir))
                foreach (var f in Directory.GetFiles(DailyAnalyzer.ReportDir, "report_*.txt"))
                    l.Add(Path.GetFileNameWithoutExtension(f).Substring(7));
            l.Sort(StringComparer.Ordinal);
            l.Reverse();
            return Json(l);
        }

        private static DateTime _liveT = DateTime.MinValue;
        private static CerboData _liveD;
        private static string _liveErr = "";
        private static bool _liveBusy = false;

        /// <summary>Aktuelle Werte des Gesamtsystems vom Cerbo für die Live-Karte im Dashboard (belastet die Akkus nicht).</summary>
        public static string CerboLive()
        {
            var c = Settings.Current;
            bool useMqtt = c.SocSource == "Mqtt" || c.CerboRecord == "Mqtt";
            bool useModbus = !useMqtt && (c.SocSource == "Modbus" || c.CerboRecord == "Modbus") && !string.IsNullOrWhiteSpace(c.ModbusHost);
            if (!useMqtt && !useModbus) return Json(new { Configured = false });

            CerboData d = null; string err = null;
            if (useMqtt)
            {
                if (string.IsNullOrWhiteSpace(c.MqttHost) || string.IsNullOrWhiteSpace(c.MqttPortalId)) err = "MQTT-Adresse oder Portal-ID fehlt";
                else
                {
                    CerboMqtt.EnsureRunning();
                    d = CerboMqtt.GetData();
                    if (d == null) err = "noch keine MQTT-Daten (" + CerboMqtt.Status + ")";
                }
            }
            else
            {
                // Modbus: höchstens alle 8 Sekunden wirklich beim Cerbo nachfragen, viele Browser teilen sich den Zwischenspeicher
                bool refresh = false;
                lock (typeof(AnalysisApi))
                {
                    if (!_liveBusy && (DateTime.Now - _liveT).TotalSeconds >= 8) { _liveBusy = true; refresh = true; }
                }
                if (refresh)
                {
                    try { string e2; var nd = CerboModbus.Read(out e2); _liveD = nd; _liveErr = e2 ?? ""; _liveT = DateTime.Now; }
                    finally { _liveBusy = false; }
                }
                d = _liveD; err = _liveErr;
            }

            if (d == null) return Json(new { Configured = true, Ok = false, Error = err ?? "" });
            return Json(new
            {
                Configured = true, Ok = true, Source = d.Source, Time = d.Time.ToString("HH:mm:ss"),
                d.Soc, d.Voltage, d.Current, d.Power, d.Temperature, d.MinCell, d.MaxCell, DeltaMv = d.DeltaMv, d.Modules
            });
        }

        public static string CerboTest(string source, out bool ok)
        {
            string err = null; CerboData d = null;
            if (source == "mqtt")
            {
                CerboMqtt.EnsureRunning();
                for (int i = 0; i < 100 && (d = CerboMqtt.GetData()) == null; i++) System.Threading.Thread.Sleep(100);
                if (d == null) err = "Keine Daten innerhalb von 10 Sekunden. Status: " + CerboMqtt.Status + ". Portal-ID und MQTT-Einstellung am Cerbo prüfen.";
            }
            else d = CerboModbus.Read(out err);

            ok = d != null;
            return Json(new { ok = ok, text = d != null ? d.Source + ": " + d.Describe() : "", error = err ?? "" });
        }
    }
}
