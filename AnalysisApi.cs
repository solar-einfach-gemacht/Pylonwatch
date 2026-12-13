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

        // Balancing-Phasen der letzten Tage (aus dem BAL-Flag der samples_*.csv)
        public static string Balancing(int days)
        {
            days = Math.Max(1, Math.Min(days, 90));
            var sessions = new List<object>();
            bool hasAnyBalInfo = false;
            double minStartV = 999.0;
            double maxBmsRise = -999.0;
            double sumDuration = 0.0;
            int stepFallback = Math.Max(1, Settings.Current.SampleIntervalMinutes);

            for (int back = 0; back < days; back++)
            {
                DateTime d = DateTime.Today.AddDays(-back);
                if (!File.Exists(DataRecorder.SamplePath(d))) continue;
                var allDay = DailyAnalyzer.ReadSamples(d);
                if (allDay.Any(s => s.HasBalInfo)) hasAnyBalInfo = true;

                foreach (var g in allDay.GroupBy(s => s.Group * 100 + s.Id).OrderBy(g => g.Key))
                {
                    var list = g.OrderBy(s => s.Time).ToList();
                    int i = 0;
                    while (i < list.Count)
                    {
                        if (list[i].BalMask == 0) { i++; continue; }

                        int startIdx = i;
                        var run = new List<Sample> { list[i] };
                        i++;
                        while (i < list.Count && list[i].BalMask != 0 && (list[i].Time - run[run.Count - 1].Time).TotalMinutes <= 45)
                        {
                            run.Add(list[i]);
                            i++;
                        }
                        int endIdx = i - 1;

                        Sample first = run[0];
                        Sample last = run[run.Count - 1];
                        Sample before = (startIdx > 0 && (first.Time - list[startIdx - 1].Time).TotalMinutes <= 35) ? list[startIdx - 1] : null;
                        Sample after = (endIdx + 1 < list.Count && (list[endIdx + 1].Time - last.Time).TotalMinutes <= 45) ? list[endIdx + 1] : null;

                        double durMin = Math.Round((last.Time - first.Time).TotalMinutes, 0);
                        double[] cellMin = new double[16];
                        for (int k = 0; k < run.Count; k++)
                        {
                            double dt = (k + 1 < run.Count)
                                ? Math.Min(45.0, Math.Max(1.0, (run[k + 1].Time - run[k].Time).TotalMinutes))
                                : (after != null ? Math.Min(stepFallback, Math.Max(1.0, (after.Time - run[k].Time).TotalMinutes)) : stepFallback);
                            for (int c = 0; c < 16; c++)
                                if ((run[k].BalMask & (1 << c)) != 0) cellMin[c] += dt;
                        }

                        var activeList = new List<string>();
                        for (int c = 0; c < 16; c++)
                            if (cellMin[c] > 0) activeList.Add("Z" + (c + 1) + " (" + Math.Round(cellMin[c], 0).ToString(CultureInfo.InvariantCulture) + "m)");

                        double startMaxCell = first.Cells.Where(v => v > 0).DefaultIfEmpty(0).Max();
                        double startMinCell = first.Cells.Where(v => v > 0).DefaultIfEmpty(0).Min();
                        double endMaxCell = last.Cells.Where(v => v > 0).DefaultIfEmpty(0).Max();
                        double endDelta = after != null ? after.DeltaMv : last.DeltaMv;

                        double bmsStart = before != null ? before.Temp : first.Temp;
                        double bmsMax = run.Max(s => s.Temp);
                        double bmsRise = Math.Round(bmsMax - bmsStart, 1);
                        double cellTStart = before != null ? before.CellTempMax : first.CellTempMax;
                        double cellTMax = run.Max(s => s.CellTempMax);
                        double cellTRise = Math.Round(cellTMax - cellTStart, 1);

                        string endState;
                        if (after != null && after.BalMask == 0)
                            endState = after.Current < -1.0 ? "abgebrochen (Entladung)" : "beendet (BAL=N)";
                        else
                            endState = "offen / Messfensterende";

                        if (first.Voltage > 10 && first.Voltage < minStartV) minStartV = first.Voltage;
                        if (bmsRise > maxBmsRise) maxBmsRise = bmsRise;
                        sumDuration += Math.Max(durMin, stepFallback);

                        sessions.Add(new
                        {
                            Date = d.ToString("yyyy-MM-dd"),
                            Uid = g.Key,
                            StartTime = first.Time.ToString("HH:mm"),
                            EndTime = last.Time.ToString("HH:mm"),
                            DurationMin = (int)durMin,
                            Samples = run.Count,
                            StartVoltage = Math.Round(first.Voltage, 2),
                            MaxVoltage = Math.Round(run.Max(s => s.Voltage), 2),
                            StartMaxCell = Math.Round(startMaxCell, 3),
                            StartMinCell = Math.Round(startMinCell, 3),
                            EndMaxCell = Math.Round(endMaxCell, 3),
                            StartSoc = first.Soc,
                            EndSoc = last.Soc,
                            StartCurrent = Math.Round(first.Current, 1),
                            EndCurrent = Math.Round(last.Current, 1),
                            StartDeltaMv = Math.Round(first.DeltaMv, 0),
                            EndDeltaMv = Math.Round(endDelta, 0),
                            BmsTempStart = Math.Round(bmsStart, 1),
                            BmsTempMax = Math.Round(bmsMax, 1),
                            BmsTempRise = bmsRise,
                            CellTempStart = Math.Round(cellTStart, 1),
                            CellTempMax = Math.Round(cellTMax, 1),
                            CellTempRise = cellTRise,
                            MaxActiveCells = run.Max(s => Util.PopCount(s.BalMask)),
                            ActiveCells = string.Join(", ", activeList),
                            EndState = endState
                        });
                    }
                }
            }

            return Json(new
            {
                HasBalInfo = hasAnyBalInfo,
                Count = sessions.Count,
                MinStartVoltage = minStartV < 999.0 ? (double?)Math.Round(minStartV, 2) : null,
                AvgDurationMin = sessions.Count > 0 ? (double?)Math.Round(sumDuration / sessions.Count, 0) : null,
                MaxBmsRise = maxBmsRise > -999.0 ? (double?)Math.Round(maxBmsRise, 1) : null,
                Sessions = sessions
            });
        }

        // Zeitverlauf eines Akkus an einem bestimmten Tag für die Balancing-Detailgrafik
        public static string BalancingDetail(DateTime day, int uid)
        {
            var rows = DailyAnalyzer.ReadSamples(day)
                .Where(s => s.Group * 100 + s.Id == uid)
                .OrderBy(s => s.Time)
                .Select(s => new
                {
                    T = s.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                    V = Math.Round(s.Voltage, 2),
                    I = Math.Round(s.Current, 1),
                    Soc = s.Soc,
                    Delta = Math.Round(s.DeltaMv, 0),
                    BmsT = Math.Round(s.Temp, 1),
                    CellT = Math.Round(s.CellTempMax, 1),
                    MaxCell = Math.Round(s.Cells.Where(c => c > 0).DefaultIfEmpty(0).Max(), 3),
                    MinCell = Math.Round(s.Cells.Where(c => c > 0).DefaultIfEmpty(0).Min(), 3),
                    BalCnt = Util.PopCount(s.BalMask),
                    BalCells = Util.FormatBalMask(s.BalMask)
                }).ToList();

            return Json(new { Date = day.ToString("yyyy-MM-dd"), Uid = uid, Rows = rows });
        }

        // Verfügbare Tage mit Drift-Studien-Daten
        public static string DriftDates()
        {
            return Json(new
            {
                Enabled = Settings.Current.DriftFocusEnabled,
                Status = DriftFocusTracker.StatusText,
                Dates = DriftRecorder.AvailableDates()
            });
        }

        // Messdaten der Drift-Studie für einen Tag (data/drift/drift_JJJJ-MM-TT.csv)
        public static string Drift(DateTime day)
        {
            string path = DriftRecorder.PathFor(day);
            if (!File.Exists(path)) return Json(new { Exists = false, Date = day.ToString("yyyy-MM-dd"), Batteries = new object[0], Rows = new object[0] });

            var rows = new List<object>();
            var batMeta = new Dictionary<int, Tuple<string, string, int, double, int, int>>(); // Device, Fw, Count, MaxDelta, MinSoc, MaxSoc

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string line = sr.ReadLine(); // Header
                while ((line = sr.ReadLine()) != null)
                {
                    var p = line.Split(';');
                    if (p.Length < 16) continue;
                    try
                    {
                        int grp = int.Parse(p[1]);
                        int id = int.Parse(p[2]);
                        int uid = grp * 100 + id;
                        string dev = p[3];
                        string fw = p[4];
                        int soc = int.Parse(p[5]);
                        double volt = double.Parse(p[6], CultureInfo.InvariantCulture);
                        double curr = double.Parse(p[7], CultureInfo.InvariantCulture);
                        double temp = double.Parse(p[8], CultureInfo.InvariantCulture);
                        double cellTMax = double.Parse(p[10], CultureInfo.InvariantCulture);
                        double cellMin = double.Parse(p[11], CultureInfo.InvariantCulture);
                        double cellMax = double.Parse(p[12], CultureInfo.InvariantCulture);
                        double delta = double.Parse(p[13], CultureInfo.InvariantCulture);
                        string status = p[14];
                        string bal = p[15];

                        rows.Add(new
                        {
                            T = p[0],
                            Uid = uid,
                            Soc = soc,
                            V = Math.Round(volt, 2),
                            I = Math.Round(curr, 1),
                            Temp = Math.Round(temp, 1),
                            CellT = Math.Round(cellTMax, 1),
                            CellMin = Math.Round(cellMin, 3),
                            CellMax = Math.Round(cellMax, 3),
                            Delta = Math.Round(delta, 0),
                            Status = status,
                            Bal = bal
                        });

                        Tuple<string, string, int, double, int, int> m;
                        if (!batMeta.TryGetValue(uid, out m))
                            batMeta[uid] = Tuple.Create(dev, fw, 1, delta, soc, soc);
                        else
                            batMeta[uid] = Tuple.Create(
                                m.Item1 != "Unbekannt" ? m.Item1 : dev,
                                m.Item2 != "Unbekannt" ? m.Item2 : fw,
                                m.Item3 + 1,
                                Math.Max(m.Item4, delta),
                                Math.Min(m.Item5, soc),
                                Math.Max(m.Item6, soc));
                    }
                    catch { }
                }
            }

            var bats = batMeta.OrderBy(k => k.Key).Select(k => new
            {
                Uid = k.Key,
                Device = k.Value.Item1,
                Firmware = k.Value.Item2,
                Count = k.Value.Item3,
                MaxDelta = Math.Round(k.Value.Item4, 0),
                MinSoc = k.Value.Item5,
                MaxSoc = k.Value.Item6
            }).ToList();

            return Json(new { Exists = true, Date = day.ToString("yyyy-MM-dd"), Batteries = bats, Rows = rows });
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
