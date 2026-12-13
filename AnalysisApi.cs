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
                var pick = smp.OrderByDescending(s => s.DeltaMv).First();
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

        // Balancing-Auswertung eines Tages (BAL-Flag aus 'bat N' + BMS-Temperaturverlauf)
        public static string Balancing(DateTime day, int uid)
        {
            var allSamples = DailyAnalyzer.ReadSamples(day);
            if (allSamples.Count == 0)
            {
                return Json(new { Exists = false, Date = day.ToString("yyyy-MM-dd") });
            }

            var byUid = allSamples
                .GroupBy(s => s.Group * 100 + s.Id)
                .OrderBy(g => g.Key)
                .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Time).ToList());

            var uids = byUid.Keys.ToList();
            bool anyBalInfo = allSamples.Any(s => s.HasBalInfo);

            // Übersicht aller Akkus, bei denen an diesem Tag Balancing aktiv war
            var overview = new List<object>();
            var balUids = new HashSet<int>();
            foreach (var kv in byUid)
            {
                var sessions = ExtractBalancingSessions(day, kv.Value);
                if (sessions.Count == 0) continue;
                balUids.Add(kv.Key);
                var first = sessions[0];
                var last = sessions[sessions.Count - 1];
                double totalMin = Math.Round(sessions.Sum(x => x.DurationMin), 0);
                double maxTempRise = Math.Round(sessions.Max(x => x.BmsTempRise), 1);
                int unionMask = 0;
                foreach (var ss in sessions) unionMask |= ss.UnionMask;

                overview.Add(new
                {
                    Uid = kv.Key,
                    Sessions = sessions.Count,
                    StartTime = first.StartTime,
                    EndTime = last.EndTime,
                    DurationMin = totalMin,
                    StartVoltage = first.StartVoltage,
                    StartMaxCell = first.StartMaxCell,
                    StartDeltaMv = first.StartDeltaMv,
                    EndDeltaMv = last.EndDeltaMv,
                    BmsTempRise = maxTempRise,
                    ActiveCells = Util.FormatBalMask(unionMask)
                });
            }

            // Standard-Akku wählen: bevorzugt erster Akku mit aktivem Balancing
            if (uid <= 0 || !byUid.ContainsKey(uid))
                uid = uids.FirstOrDefault(u => balUids.Contains(u));
            if (uid <= 0) uid = uids[0];

            var list = byUid[uid];
            var selSessions = ExtractBalancingSessions(day, list);
            var cellMinutes = EstimateCellMinutes(list);

            var points = list.Select(s =>
            {
                var valid = s.Cells.Where(c => c > 0).ToList();
                double cMax = valid.Count > 0 ? Math.Round(valid.Max(), 3) : 0;
                double cMin = valid.Count > 0 ? Math.Round(valid.Min(), 3) : 0;
                return new
                {
                    T = s.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                    V = Math.Round(s.Voltage, 2),
                    CMax = cMax,
                    CMin = cMin,
                    Delta = s.DeltaMv,
                    Temp = Math.Round(s.Temp, 1),
                    CTemp = Math.Round(s.CellTempMax, 1),
                    Curr = Math.Round(s.Current, 2),
                    Soc = s.Soc,
                    BalCnt = Util.PopCount(s.BalMask),
                    BalCells = Util.FormatBalMask(s.BalMask)
                };
            }).ToList();

            return Json(new
            {
                Exists = true,
                Date = day.ToString("yyyy-MM-dd"),
                HasBalInfo = anyBalInfo,
                Uid = uid,
                Uids = uids.Select(u => new { Uid = u, HasBal = balUids.Contains(u) }).ToList(),
                Overview = overview,
                Sessions = selSessions.Select(x => new
                {
                    x.StartTime, x.EndTime, x.DurationMin,
                    x.StartVoltage, x.StartMaxCell, x.StartMinCell, x.StartDeltaMv, x.StartSoc, x.StartCurrent,
                    x.EndVoltage, x.EndDeltaMv, x.EndSoc, x.EndCurrent, x.EndReason,
                    x.StartBmsTemp, x.MaxBmsTemp, x.BmsTempRise, x.CellTempRise,
                    x.MaxBalCells, x.ActiveCells
                }).ToList(),
                CellMinutes = cellMinutes.Take(15).Select(m => Math.Round(m, 1)).ToArray(),
                Points = points
            });
        }

        private class BalSession
        {
            public string StartTime, EndTime, EndReason, ActiveCells;
            public double DurationMin;
            public double StartVoltage, StartMaxCell, StartMinCell, StartDeltaMv, StartCurrent;
            public int StartSoc, EndSoc, MaxBalCells, UnionMask;
            public double EndVoltage, EndDeltaMv, EndCurrent;
            public double StartBmsTemp, MaxBmsTemp, BmsTempRise, CellTempRise;
        }

        private static List<BalSession> ExtractBalancingSessions(DateTime day, List<Sample> list)
        {
            var res = new List<BalSession>();
            int n = list.Count;
            int i = 0;
            while (i < n)
            {
                if (list[i].BalMask == 0) { i++; continue; }
                int start = i;
                int end = i;
                int unionMask = list[i].BalMask;
                int maxCnt = Util.PopCount(list[i].BalMask);
                double maxBmsT = list[i].Temp;
                double maxCellT = list[i].CellTempMax;

                // Zusammenhängende Phase (erlaubt bis zu 35 Min Abstand wegen SlowSampleMinutes)
                int j = i + 1;
                while (j < n && list[j].BalMask != 0 && (list[j].Time - list[end].Time).TotalMinutes <= 35)
                {
                    end = j;
                    unionMask |= list[j].BalMask;
                    int cnt = Util.PopCount(list[j].BalMask);
                    if (cnt > maxCnt) maxCnt = cnt;
                    if (list[j].Temp > maxBmsT) maxBmsT = list[j].Temp;
                    if (list[j].CellTempMax > maxCellT) maxCellT = list[j].CellTempMax;
                    j++;
                }

                var s0 = list[start];
                var s1 = list[end];
                var valid0 = s0.Cells.Where(c => c > 0).ToList();
                double durMin = (s1.Time - s0.Time).TotalMinutes;
                if (durMin < 1.0)
                {
                    if (end + 1 < n) durMin = Math.Min(Settings.Current.SampleIntervalMinutes, (list[end + 1].Time - s1.Time).TotalMinutes);
                    else durMin = Settings.Current.SampleIntervalMinutes;
                }

                string endReason;
                if (end + 1 < n && (list[end + 1].Time - s1.Time).TotalMinutes <= 45)
                {
                    var next = list[end + 1];
                    endReason = next.Current < -2.0 ? "Abbruch (Entladung)" : "Abgeschlossen (BAL=N)";
                }
                else if (day.Date == DateTime.Today && (DateTime.Now - s1.Time).TotalMinutes <= 45)
                    endReason = "Aktiv (läuft noch)";
                else
                    endReason = "Ende Messfenster";

                res.Add(new BalSession
                {
                    StartTime = s0.Time.ToString("HH:mm"),
                    EndTime = s1.Time.ToString("HH:mm"),
                    DurationMin = Math.Round(durMin, 0),
                    StartVoltage = Math.Round(s0.Voltage, 2),
                    StartMaxCell = valid0.Count > 0 ? Math.Round(valid0.Max(), 3) : 0,
                    StartMinCell = valid0.Count > 0 ? Math.Round(valid0.Min(), 3) : 0,
                    StartDeltaMv = s0.DeltaMv,
                    StartSoc = s0.Soc,
                    StartCurrent = Math.Round(s0.Current, 2),
                    EndVoltage = Math.Round(s1.Voltage, 2),
                    EndDeltaMv = s1.DeltaMv,
                    EndSoc = s1.Soc,
                    EndCurrent = Math.Round(s1.Current, 2),
                    EndReason = endReason,
                    StartBmsTemp = Math.Round(s0.Temp, 1),
                    MaxBmsTemp = Math.Round(maxBmsT, 1),
                    BmsTempRise = Math.Round(maxBmsT - s0.Temp, 1),
                    CellTempRise = Math.Round(maxCellT - s0.CellTempMax, 1),
                    MaxBalCells = maxCnt,
                    UnionMask = unionMask,
                    ActiveCells = Util.FormatBalMask(unionMask)
                });

                i = j;
            }
            return res;
        }

        private static double[] EstimateCellMinutes(List<Sample> list)
        {
            double[] mins = new double[16];
            int defStep = Math.Max(1, Settings.Current.SampleIntervalMinutes);
            for (int i = 0; i < list.Count; i++)
            {
                int mask = list[i].BalMask;
                if (mask == 0) continue;
                double step;
                if (i + 1 < list.Count) step = Math.Min(30.0, Math.Max(0.5, (list[i + 1].Time - list[i].Time).TotalMinutes));
                else if (i > 0) step = Math.Min(15.0, Math.Max(0.5, (list[i].Time - list[i - 1].Time).TotalMinutes));
                else step = defStep;

                for (int c = 0; c < 16; c++)
                    if ((mask & (1 << c)) != 0) mins[c] += step;
            }
            return mins;
        }

        // Daten der optionalen Drift-Studie (data/drift/drift_JJJJ-MM-TT.csv)
        public static string Drift(DateTime day, int uid)
        {
            var dates = DriftRecorder.AvailableDates();
            string dateStr = day.ToString("yyyy-MM-dd");
            string path = DriftRecorder.PathFor(day);
            bool enabled = Settings.Current.DriftFocusEnabled;
            string status = DriftFocusTracker.StatusText;

            if (!File.Exists(path))
            {
                return Json(new { Enabled = enabled, Status = status, Dates = dates, Exists = false, Date = dateStr });
            }

            var byUid = new Dictionary<int, List<object[]>>();
            var meta = new Dictionary<int, Tuple<string, string>>();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string line = sr.ReadLine(); // Header
                while ((line = sr.ReadLine()) != null)
                {
                    try
                    {
                        var p = line.Split(';');
                        if (p.Length < 16) continue;
                        int g = int.Parse(p[1]);
                        int id = int.Parse(p[2]);
                        int u = g * 100 + id;
                        if (!meta.ContainsKey(u)) meta[u] = Tuple.Create(p[3], p[4]);

                        int soc = int.Parse(p[5]);
                        double volt = double.Parse(p[6], CultureInfo.InvariantCulture);
                        double curr = double.Parse(p[7], CultureInfo.InvariantCulture);
                        double temp = double.Parse(p[8], CultureInfo.InvariantCulture);
                        double cMin = double.Parse(p[11], CultureInfo.InvariantCulture);
                        double cMax = double.Parse(p[12], CultureInfo.InvariantCulture);
                        double delta = double.Parse(p[13], CultureInfo.InvariantCulture);

                        List<object[]> rows;
                        if (!byUid.TryGetValue(u, out rows)) { rows = new List<object[]>(); byUid[u] = rows; }
                        rows.Add(new object[] { p[0], soc, delta, curr, volt, temp, cMin, cMax, p[14] });
                    }
                    catch { }
                }
            }

            var uids = byUid.Keys.OrderBy(x => x).ToList();
            if (uids.Count == 0)
            {
                return Json(new { Enabled = enabled, Status = status, Dates = dates, Exists = false, Date = dateStr });
            }

            if (uid <= 0 || !byUid.ContainsKey(uid)) uid = uids[0];
            var pts = byUid[uid];
            var peak = pts.OrderByDescending(r => (double)r[2]).First();
            var mInfo = meta.ContainsKey(uid) ? meta[uid] : Tuple.Create("Unbekannt", "Unbekannt");

            return Json(new
            {
                Enabled = enabled,
                Status = status,
                Dates = dates,
                Exists = true,
                Date = dateStr,
                Uid = uid,
                Uids = uids,
                Device = mInfo.Item1,
                Firmware = mInfo.Item2,
                Summary = new
                {
                    Count = pts.Count,
                    MaxDeltaMv = (double)peak[2],
                    SocAtMax = (int)peak[1],
                    CurrentAtMax = (double)peak[3],
                    TimeAtMax = (string)peak[0],
                    MinSoc = pts.Min(r => (int)r[1]),
                    MaxSoc = pts.Max(r => (int)r[1])
                },
                Points = pts
            });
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
