using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PylontechDeluxe
{
    /// <summary>
    /// Verdichtet die Rohdaten eines Tages zu einer Zusammenfassung pro Akku
    /// und verwaltet die Tages-Dateien (data/daily, data/reports).
    /// </summary>
    public static class DailyAnalyzer
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { WriteIndented = true };

        public static string DailyDir { get { return Path.Combine(Settings.Current.DataDir, "daily"); } }
        public static string ReportDir { get { return Path.Combine(Settings.Current.DataDir, "reports"); } }
        public static string SummaryPath(DateTime d) { return Path.Combine(DailyDir, "summary_" + d.ToString("yyyy-MM-dd") + ".json"); }
        public static string ReportPath(DateTime d) { return Path.Combine(ReportDir, "report_" + d.ToString("yyyy-MM-dd") + ".txt"); }

        // ---------- Rohdaten lesen ----------
        public static List<Sample> ReadSamples(DateTime day)
        {
            var list = new List<Sample>();
            string path = DataRecorder.SamplePath(day);
            if (!File.Exists(path)) return list;

            // FileShare.ReadWrite: der Recorder darf parallel weiterschreiben
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs))
            {
                string line = sr.ReadLine(); // Header
                while ((line = sr.ReadLine()) != null)
                {
                    try
                    {
                        string[] p = line.Split(';');
                        if (p.Length < 14) continue;
                        var s = new Sample();
                        s.Time = DateTime.ParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        s.Group = int.Parse(p[1]); s.Id = int.Parse(p[2]); s.Soc = int.Parse(p[3]);
                        s.Voltage = D(p[4]); s.Current = D(p[5]); s.Temp = D(p[6]); s.CellTempMax = D(p[7]);
                        s.DeltaMv = D(p[10]); s.Soh = int.Parse(p[11]); s.Cycles = int.Parse(p[12]); s.Alarm = int.Parse(p[13]);
                        for (int i = 0; i < 16 && 14 + i < p.Length; i++)
                            if (p[14 + i].Length > 0) s.Cells[i] = D(p[14 + i]);
                        if (p.Length > 30 && p[30].Length > 0) s.CellTempMin = D(p[30]);
                        if (p.Length > 31)
                        {
                            s.HasBalInfo = true;
                            if (p[31].Length > 0) s.BalMask = Util.ParseBalMask(p[31]);
                        }
                        list.Add(s);
                    }
                    catch { /* defekte Zeile ignorieren */ }
                }
            }
            return list;
        }

        private static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        // ---------- Tagesauswertung ----------
        public static List<BatterySummary> Analyze(DateTime day)
        {
            var result = new List<BatterySummary>();
            var samples = ReadSamples(day);
            foreach (var g in samples.GroupBy(s => s.Group * 100 + s.Id).OrderBy(g => g.Key))
                result.Add(Summarize(day, g.OrderBy(s => s.Time).ToList()));
            return result;
        }

        private static BatterySummary Summarize(DateTime day, List<Sample> list)
        {
            var cfg = Settings.Current;
            var s = new BatterySummary
            {
                Date = day.ToString("yyyy-MM-dd"),
                Group = list[0].Group,
                Id = list[0].Id,
                Samples = list.Count
            };

            var deltas = list.Select(x => x.DeltaMv).ToList();
            s.DeltaMedian = Math.Round(Util.Median(deltas), 1);
            s.DeltaMax = deltas.Max();

            var hi = list.Where(x => x.Soc >= cfg.HighSocThreshold).ToList();
            s.HighSocSamples = hi.Count;
            if (hi.Count > 0)
            {
                var hd = hi.Select(x => x.DeltaMv).ToList();
                s.DeltaHighSocMedian = Math.Round(Util.Median(hd), 1);
                s.DeltaHighSocMax = hd.Max();
            }

            var idle = list.Where(x => Math.Abs(x.Current) <= 1.0).ToList();
            s.IdleSamples = idle.Count;
            if (idle.Count > 0) s.DeltaIdleMedian = Math.Round(Util.Median(idle.Select(x => x.DeltaMv).ToList()), 1);

            if (hi.Count > 0) s.VoltHighSocMax = Math.Round(hi.Max(x => x.Voltage), 2);
            var charging = list.Where(x => x.Current > 0.5 && !double.IsNaN(x.CellTempMin)).ToList();
            if (charging.Count > 0) s.ColdChargeMin = charging.Min(x => x.CellTempMin);

            s.SocMin = list.Min(x => x.Soc);
            s.SocMax = list.Max(x => x.Soc);
            s.TempMax = list.Max(x => x.Temp);
            s.CellTempMax = list.Max(x => x.CellTempMax);
            s.MaxChargeA = list.Max(x => x.Current);
            s.MaxDischargeA = list.Min(x => x.Current);
            s.AlarmSamples = list.Count(x => x.Alarm == 1);
            var withSoh = list.Where(x => x.Soh > 0).ToList();
            if (withSoh.Count > 0) s.Soh = withSoh.Last().Soh;
            var withCyc = list.Where(x => x.Cycles > 0).ToList();
            if (withCyc.Count > 0) s.Cycles = withCyc.Last().Cycles;

            // Ausreißer-Zelle: bei Ladeende (falls vorhanden) sonst über alle Daten
            var basis = hi.Count >= 3 ? hi : list;
            double[] devSum = new double[16]; int[] cnt = new int[16]; int[] minCnt = new int[16]; int[] maxCnt = new int[16];
            foreach (var x in basis)
            {
                var idx = Enumerable.Range(0, 16).Where(i => x.Cells[i] > 0).ToList();
                if (idx.Count < 4) continue;
                double mean = idx.Average(i => x.Cells[i]);
                int iMin = idx.OrderBy(i => x.Cells[i]).First();
                int iMax = idx.OrderByDescending(i => x.Cells[i]).First();
                minCnt[iMin]++; maxCnt[iMax]++;
                foreach (int i in idx) { devSum[i] += (x.Cells[i] - mean) * 1000.0; cnt[i]++; }
            }
            int best = -1; double bestAbs = 0;
            for (int i = 0; i < 16; i++)
            {
                if (cnt[i] == 0) continue;
                double dev = devSum[i] / cnt[i];
                if (Math.Abs(dev) > bestAbs) { bestAbs = Math.Abs(dev); best = i; }
            }
            if (best >= 0)
            {
                double dev = devSum[best] / cnt[best];
                s.OutlierCell = best + 1;
                s.OutlierDevMv = Math.Round(dev, 1);
                s.OutlierShare = Math.Round((dev < 0 ? minCnt[best] : maxCnt[best]) / (double)basis.Count, 2);
            }
            return s;
        }

        // ---------- Verlauf ----------
        public static List<BatterySummary> LoadHistory(DateTime beforeDay, int days)
        {
            var all = new List<BatterySummary>();
            if (!Directory.Exists(DailyDir)) return all;
            DateTime from = beforeDay.Date.AddDays(-days);
            foreach (var f in Directory.GetFiles(DailyDir, "summary_*.json"))
            {
                string n = Path.GetFileNameWithoutExtension(f).Substring(8);
                DateTime d;
                if (!DateTime.TryParseExact(n, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Date < from || d.Date >= beforeDay.Date) continue;
                try
                {
                    var l = JsonSerializer.Deserialize<List<BatterySummary>>(File.ReadAllText(f));
                    if (l != null) all.AddRange(l);
                }
                catch { }
            }
            return all;
        }

        /// <summary>Alle gespeicherten Tageszusammenfassungen mit from &lt;= Datum &lt; toExclusive.</summary>
        public static List<BatterySummary> LoadRange(DateTime from, DateTime toExclusive)
        {
            var all = new List<BatterySummary>();
            if (!Directory.Exists(DailyDir)) return all;
            foreach (var f in Directory.GetFiles(DailyDir, "summary_*.json"))
            {
                string n = Path.GetFileNameWithoutExtension(f).Substring(8);
                DateTime d;
                if (!DateTime.TryParseExact(n, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Date < from.Date || d.Date >= toExclusive.Date) continue;
                try
                {
                    var l = JsonSerializer.Deserialize<List<BatterySummary>>(File.ReadAllText(f));
                    if (l != null) all.AddRange(l);
                }
                catch { }
            }
            return all;
        }

        public static List<BatterySummary> HistoryForBattery(int uid, int days)
        {
            var list = LoadHistory(DateTime.Today, days).Where(s => s.Uid == uid).ToList();
            list.AddRange(Analyze(DateTime.Today).Where(s => s.Uid == uid));
            return list.OrderBy(s => s.Date, StringComparer.Ordinal).ToList();
        }

        // ---------- Abgeschlossene Tage automatisch zusammenfassen ----------
        public static List<DateTime> EnsureDailySummaries()
        {
            var done = new List<DateTime>();
            string dir = DataRecorder.SamplesDir;
            if (!Directory.Exists(dir)) return done;

            var dates = new List<DateTime>();
            foreach (var f in Directory.GetFiles(dir, "samples_*.csv"))
            {
                string n = Path.GetFileNameWithoutExtension(f).Substring(8);
                DateTime d;
                if (DateTime.TryParseExact(n, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Date < DateTime.Today)
                    dates.Add(d.Date);
            }

            foreach (var d in dates.OrderBy(x => x))
            {
                if (File.Exists(SummaryPath(d))) continue;
                var sums = Analyze(d);
                Directory.CreateDirectory(DailyDir);
                File.WriteAllText(SummaryPath(d), JsonSerializer.Serialize(sums, JsonOpts));

                var all = LoadHistory(d, 60).Concat(sums).ToList();
                var results = HealthEvaluator.Evaluate(all, d);
                Directory.CreateDirectory(ReportDir);
                File.WriteAllText(ReportPath(d), ReportBuilder.Build(d, sums, results, HealthEvaluator.BuildInfo(all, d)));
                done.Add(d);
                Console.WriteLine("Tagesauswertung erstellt: " + d.ToString("yyyy-MM-dd"));
            }
            return done;
        }
    }
}
