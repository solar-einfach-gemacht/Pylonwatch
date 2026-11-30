using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PylontechDeluxe
{
    /// <summary>Kennzahlen eines Akkus für einen Kalendermonat.</summary>
    public class MonthStat
    {
        public string Month { get; set; }                 // "2026-11"
        public int Group { get; set; }
        public int Id { get; set; }
        public int Uid { get { return Group * 100 + Id; } }
        public int DaysWithData { get; set; }
        public int ChargeEndDays { get; set; }            // Tage mit Ladeende (SOC >= Schwelle)
        public double DeltaHighMedian { get; set; }       // typische Zelldifferenz am Ladeende (Median der Tageswerte)
        public double DeltaHighMax { get; set; }          // höchste Spitze am Ladeende
        public int DaysAboveWarn { get; set; }            // Tage, an denen der Tageswert über dem Warnwert lag
        public int DaysPeak { get; set; }                 // Tage mit Spitze >= 50 mV
        public int OutlierCell { get; set; }              // Zelle, die an den meisten Tagen auffiel (0 = keine)
        public int OutlierDays { get; set; }
        public double OutlierMeanDev { get; set; }
        public double TempMax { get; set; }
        public int AlarmDays { get; set; }
        public int Soh { get; set; }
        public int Score { get; set; }                    // Bewertung am Monatsende
        public string Grade { get; set; }
        public double? PrevDeltaHighMedian { get; set; }  // Vormonat (nur wenn beide Monate vergleichbar sind)
        public double? ChangeMv { get; set; }
    }

    /// <summary>Monatsauswertung: Kennzahlen, Fazit und Bericht aus den Tageszusammenfassungen.</summary>
    public static class MonthlyAnalyzer
    {
        public const double PeakMv = 50;
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { WriteIndented = true };

        public static string Dir { get { return Path.Combine(Settings.Current.DataDir, "monthly"); } }
        public static string JsonPath(string month) { return Path.Combine(Dir, "monthly_" + month + ".json"); }
        public static string TextPath(string month) { return Path.Combine(Dir, "monthly_" + month + ".txt"); }
        private static DateTime MonthStart(string m) { return DateTime.ParseExact(m + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture); }
        private static bool Comparable(MonthStat s) { return s != null && s.ChargeEndDays >= 5; }

        public static List<string> MonthsWithData()
        {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            if (Directory.Exists(DailyAnalyzer.DailyDir))
                foreach (var f in Directory.GetFiles(DailyAnalyzer.DailyDir, "summary_*.json"))
                {
                    string n = Path.GetFileNameWithoutExtension(f).Substring(8);   // yyyy-MM-dd
                    if (n.Length == 10) set.Add(n.Substring(0, 7));
                }
            return set.ToList();
        }

        // ---------- Kennzahlen eines Monats ----------
        public static List<MonthStat> ComputeMonth(string month, bool partial)
        {
            var cfg = Settings.Current;
            DateTime start = MonthStart(month), end = start.AddMonths(1);
            var days = DailyAnalyzer.LoadRange(start, end);
            DateTime asOf = partial ? DateTime.Today : end.AddDays(-1);
            var hist = DailyAnalyzer.LoadRange(asOf.AddDays(-60), asOf.AddDays(1));
            if (partial)
            {
                var today = DailyAnalyzer.Analyze(DateTime.Today);
                days.AddRange(today); hist.AddRange(today);
            }
            var results = HealthEvaluator.Evaluate(hist, asOf).ToDictionary(r => r.Uid);

            var list = new List<MonthStat>();
            foreach (var g in days.GroupBy(s => s.Uid).OrderBy(g => g.Key))
            {
                var rows = g.ToList();
                var st = new MonthStat { Month = month, Group = rows[0].Group, Id = rows[0].Id, DaysWithData = rows.Select(r => r.Date).Distinct().Count() };

                var hi = rows.Where(r => r.HighSocSamples > 0).ToList();
                st.ChargeEndDays = hi.Select(r => r.Date).Distinct().Count();
                var good = hi.Where(r => r.HighSocSamples >= 3).ToList();
                if (good.Count == 0) good = hi;
                if (good.Count > 0)
                {
                    st.DeltaHighMedian = Math.Round(Util.Median(good.Select(r => r.DeltaHighSocMedian).ToList()), 1);
                    st.DaysAboveWarn = good.Count(r => r.DeltaHighSocMedian > cfg.DeltaWarnMv);
                }
                if (hi.Count > 0)
                {
                    st.DeltaHighMax = hi.Max(r => r.DeltaHighSocMax);
                    st.DaysPeak = hi.Count(r => r.DeltaHighSocMax >= PeakMv);
                }

                var cells = rows.Where(r => r.OutlierCell > 0 && Math.Abs(r.OutlierDevMv) >= 10).GroupBy(r => r.OutlierCell).OrderByDescending(c => c.Count()).FirstOrDefault();
                if (cells != null)
                {
                    st.OutlierCell = cells.Key;
                    st.OutlierDays = cells.Count();
                    st.OutlierMeanDev = Math.Round(cells.Average(r => r.OutlierDevMv), 1);
                }

                st.TempMax = rows.Max(r => Math.Max(r.TempMax, r.CellTempMax));
                st.AlarmDays = rows.Count(r => r.AlarmSamples > 0);
                var soh = rows.Where(r => r.Soh > 0).ToList();
                if (soh.Count > 0) st.Soh = soh.Last().Soh;

                HealthResult hr;
                if (results.TryGetValue(g.Key, out hr)) { st.Score = hr.Score; st.Grade = hr.Grade; }
                else { st.Grade = "-"; }
                list.Add(st);
            }
            return list;
        }

        private static void FillPrev(List<MonthStat> cur, List<MonthStat> prev)
        {
            if (prev == null) return;
            foreach (var s in cur)
            {
                var p = prev.FirstOrDefault(x => x.Uid == s.Uid);
                if (Comparable(s) && Comparable(p))
                {
                    s.PrevDeltaHighMedian = p.DeltaHighMedian;
                    s.ChangeMv = Math.Round(s.DeltaHighMedian - p.DeltaHighMedian, 1);
                }
            }
        }

        /// <summary>Kennzahlen aller Monate. Abgeschlossene Monate werden einmal berechnet und gespeichert.</summary>
        public static List<MonthStat> AllStats(bool includeCurrent)
        {
            string cur = DateTime.Today.ToString("yyyy-MM");
            var result = new List<MonthStat>();
            List<MonthStat> prev = null;
            foreach (var m in MonthsWithData())
            {
                bool partial = m == cur;
                if (partial && !includeCurrent) break;
                if (string.CompareOrdinal(m, cur) > 0) break;
                List<MonthStat> st = null;
                if (!partial && File.Exists(JsonPath(m)))
                {
                    try { st = JsonSerializer.Deserialize<List<MonthStat>>(File.ReadAllText(JsonPath(m))); } catch { st = null; }
                }
                if (st == null)
                {
                    st = ComputeMonth(m, partial);
                    FillPrev(st, prev);
                    if (!partial)
                    {
                        Directory.CreateDirectory(Dir);
                        File.WriteAllText(JsonPath(m), JsonSerializer.Serialize(st, JsonOpts));
                    }
                }
                result.AddRange(st);
                prev = st;
            }
            return result;
        }

        /// <summary>Erstellt für alle abgeschlossenen Monate, für die es noch keinen Bericht gibt, den Monatsbericht.</summary>
        public static List<string> EnsureMonthlyReports()
        {
            var made = new List<string>();
            var all = AllStats(false);
            foreach (var m in all.Select(s => s.Month).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                if (File.Exists(TextPath(m))) continue;
                var stats = all.Where(s => s.Month == m).ToList();
                var earlier = all.Where(s => string.CompareOrdinal(s.Month, m) < 0).ToList();
                var start = MonthStart(m);
                var days = DailyAnalyzer.LoadRange(start, start.AddMonths(1));
                Directory.CreateDirectory(Dir);
                File.WriteAllText(TextPath(m), BuildReport(m, stats, earlier, days, false));
                made.Add(m);
                Console.WriteLine("Monatsbericht erstellt: " + m);
            }
            return made;
        }

        public static string LiveReport(string month)
        {
            string cur = DateTime.Today.ToString("yyyy-MM");
            if (month != cur)
            {
                if (!File.Exists(TextPath(month))) EnsureMonthlyReports();
                return File.Exists(TextPath(month)) ? File.ReadAllText(TextPath(month)) : "Für diesen Monat gibt es keinen Bericht.";
            }
            var all = AllStats(true);
            var stats = all.Where(s => s.Month == month).ToList();
            var earlier = all.Where(s => string.CompareOrdinal(s.Month, month) < 0).ToList();
            var start = MonthStart(month);
            var days = DailyAnalyzer.LoadRange(start, start.AddMonths(1));
            days.AddRange(DailyAnalyzer.Analyze(DateTime.Today));
            return BuildReport(month, stats, earlier, days, true);
        }

        // ---------- Bericht und Fazit ----------
        private static string F0(double v) { return v.ToString("F0", CultureInfo.InvariantCulture); }
        private static string F1(double v) { return v.ToString("F1", CultureInfo.InvariantCulture); }
        private static string Sgn(double v) { return (v > 0 ? "+" : "") + v.ToString("F1", CultureInfo.InvariantCulture); }

        public static List<string> BuildFazit(string month, List<MonthStat> stats, List<MonthStat> earlier, List<BatterySummary> days, bool partial)
        {
            var cfg = Settings.Current;
            var f = new List<string>();
            if (stats.Count == 0) { f.Add("Für diesen Monat liegen keine Daten vor."); return f; }

            // 1) Gesamtbild
            int n = stats.Count;
            int gut = stats.Count(s => s.Grade == "Gut"), beo = stats.Count(s => s.Grade == "Beobachten");
            int auf = stats.Count(s => s.Grade == "Auffällig"), kri = stats.Count(s => s.Grade == "Kritisch");
            string g = n + " Akkus ausgewertet" + (partial ? " (bisheriger Stand)" : "") + ": " + gut + " Gut" +
                       (beo > 0 ? ", " + beo + " Beobachten" : "") + (auf > 0 ? ", " + auf + " Auffällig" : "") + (kri > 0 ? ", " + kri + " Kritisch" : "") +
                       " (Bewertung am " + (partial ? "heutigen Stand" : "Monatsende") + ").";
            f.Add(g);
            foreach (var s in stats.Where(x => x.Grade == "Auffällig" || x.Grade == "Kritisch"))
                f.Add(Util.Label(s.Uid) + " ist " + s.Grade + " (Score " + s.Score + "). " + HealthEvaluator.AdviceFor(s.Grade));

            // 2) Veränderung gegenüber dem Vormonat
            var withChange = stats.Where(s => s.ChangeMv.HasValue).ToList();
            if (withChange.Count == 0)
                f.Add("Kein Vergleich mit dem Vormonat möglich (erster Monat oder zu wenige Ladeende-Tage).");
            else
            {
                var worse = withChange.Where(s => s.ChangeMv.Value >= 5).OrderByDescending(s => s.ChangeMv.Value).Take(5).ToList();
                var better = withChange.Where(s => s.ChangeMv.Value <= -5).OrderBy(s => s.ChangeMv.Value).Take(3).ToList();
                if (worse.Count == 0 && better.Count == 0)
                    f.Add("Gegenüber dem Vormonat hat sich kein Akku um 5 mV oder mehr verändert. Die typische Zelldifferenz am Ladeende ist stabil.");
                if (worse.Count > 0)
                    f.Add("Verschlechtert gegenüber dem Vormonat (typische Zelldifferenz am Ladeende): " +
                          string.Join(", ", worse.Select(s => Util.Label(s.Uid) + " " + F0(s.PrevDeltaHighMedian.Value) + " -> " + F0(s.DeltaHighMedian) + " mV")) + ".");
                if (better.Count > 0)
                    f.Add("Verbessert: " + string.Join(", ", better.Select(s => Util.Label(s.Uid) + " " + F0(s.PrevDeltaHighMedian.Value) + " -> " + F0(s.DeltaHighMedian) + " mV")) + ".");
            }

            // 3) Langfristiger Trend: drei Monate in Folge schlechter
            var lastMonths = earlier.Select(e => e.Month).Distinct().OrderByDescending(x => x, StringComparer.Ordinal).Take(2).Reverse().ToList();
            if (lastMonths.Count == 2)
            {
                var longTrend = new List<string>();
                foreach (var s in stats.Where(x => Comparable(x)))
                {
                    var a = earlier.FirstOrDefault(e => e.Month == lastMonths[0] && e.Uid == s.Uid);
                    var b = earlier.FirstOrDefault(e => e.Month == lastMonths[1] && e.Uid == s.Uid);
                    if (Comparable(a) && Comparable(b) && b.DeltaHighMedian - a.DeltaHighMedian >= 1 && s.DeltaHighMedian - b.DeltaHighMedian >= 1 && s.DeltaHighMedian - a.DeltaHighMedian >= 5)
                        longTrend.Add(Util.Label(s.Uid) + " (" + F0(a.DeltaHighMedian) + " -> " + F0(b.DeltaHighMedian) + " -> " + F0(s.DeltaHighMedian) + " mV)");
                }
                if (longTrend.Count > 0) f.Add("Seit drei Monaten schlechter geworden: " + string.Join(", ", longTrend) + ". Weiter beobachten.");
            }

            // 4) Spitzen und dauerhaft auffällige Zellen
            var peaks = stats.Where(s => s.DaysPeak >= 3).OrderByDescending(s => s.DaysPeak).ToList();
            if (peaks.Count > 0)
                f.Add("Spitzen ab " + F0(PeakMv) + " mV an mindestens 3 Tagen: " + string.Join(", ", peaks.Select(s => Util.Label(s.Uid) + " (" + s.DaysPeak + " Tage, höchster Wert " + F0(s.DeltaHighMax) + " mV)")) + ".");
            var outl = stats.Where(s => s.OutlierDays >= 10 && Math.Abs(s.OutlierMeanDev) >= 15).OrderByDescending(s => Math.Abs(s.OutlierMeanDev)).ToList();
            foreach (var s in outl)
                f.Add(Util.Label(s.Uid) + ": Zelle " + s.OutlierCell + " weicht an " + s.OutlierDays + " Tagen im Mittel um " + Sgn(s.OutlierMeanDev) + " mV vom Mittelwert ab (" + (s.OutlierMeanDev < 0 ? "zu tief" : "zu hoch") + ").");

            // 5) Temperatur und Alarme
            var hot = stats.OrderByDescending(s => s.TempMax).First();
            if (hot.TempMax >= cfg.TempInfoC) f.Add("Höchste Temperatur im Monat: " + F0(hot.TempMax) + " °C bei " + Util.Label(hot.Uid) + ".");
            var alarms = stats.Where(s => s.AlarmDays > 0).ToList();
            if (alarms.Count > 0) f.Add("BMS-Alarmzustände gemeldet bei: " + string.Join(", ", alarms.Select(s => Util.Label(s.Uid) + " (" + s.AlarmDays + " Tage)")) + ".");

            // 6) Ladeende
            var dates = days.Select(d => d.Date).Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
            var chargeDates = new HashSet<string>(days.Where(d => d.HighSocSamples > 0).Select(d => d.Date));
            int gap = 0, maxGap = 0;
            foreach (var d in dates) { if (chargeDates.Contains(d)) gap = 0; else { gap++; if (gap > maxGap) maxGap = gap; } }
            var volts = days.Where(d => d.VoltHighSocMax > 0).Select(d => d.VoltHighSocMax).ToList();
            string c = "Ladeende an " + chargeDates.Count + " von " + dates.Count + " Tagen mit Daten erreicht" + (maxGap > 1 ? ", längste Pause " + maxGap + " Tage" : "") + ".";
            if (volts.Count > 0)
            {
                double v = Math.Round(Util.Median(volts), 2);
                c += " Ladeende-Spannung im Mittel " + v.ToString("F2", CultureInfo.InvariantCulture) + " V" + (v <= cfg.ChargeEndRecommendV + 0.001 ? " (schonend, bis " + F1(cfg.ChargeEndRecommendV) + " V)." : " (über deiner Empfehlung von " + F1(cfg.ChargeEndRecommendV) + " V).");
            }
            f.Add(c);
            return f;
        }

        public static string BuildReport(string month, List<MonthStat> stats, List<MonthStat> earlier, List<BatterySummary> days, bool partial)
        {
            var cfg = Settings.Current;
            var sb = new StringBuilder();
            sb.AppendLine("=== PYLONTECH MONATSBERICHT " + month + (partial ? " (bisheriger Stand)" : "") + " ===");
            sb.AppendLine("Erstellt: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            int dayCount = days.Select(d => d.Date).Distinct().Count();
            sb.AppendLine("Akkus mit Daten: " + stats.Count + " | Tage mit Daten: " + dayCount + " von " + DateTime.DaysInMonth(MonthStart(month).Year, MonthStart(month).Month));
            sb.AppendLine("Ladeende = SOC >= " + cfg.HighSocThreshold + " %. Zelldifferenz in mV. Normal bis " + F0(cfg.DeltaWarnMv) + " mV.");
            sb.AppendLine();
            sb.AppendLine("FAZIT");
            foreach (var line in BuildFazit(month, stats, earlier, days, partial)) sb.AppendLine(" - " + line);
            sb.AppendLine();
            sb.AppendLine("AKKUS");
            sb.AppendLine("Akku   Tage  Ladeende  Delta typ.  Vormonat  Änd.     Spitze  Tage>=" + F0(PeakMv) + "  Auffällige Zelle          Temp  Score  Bewertung");
            sb.AppendLine(new string('-', 125));
            foreach (var s in stats)
            {
                string cell = s.OutlierCell > 0 ? "Z" + s.OutlierCell + " " + Sgn(s.OutlierMeanDev) + " mV (" + s.OutlierDays + " T)" : "-";
                sb.AppendLine(
                    Util.Label(s.Uid).PadRight(7) + s.DaysWithData.ToString().PadRight(6) + s.ChargeEndDays.ToString().PadRight(10) +
                    (s.ChargeEndDays > 0 ? F0(s.DeltaHighMedian) : "-").PadRight(12) +
                    (s.PrevDeltaHighMedian.HasValue ? F0(s.PrevDeltaHighMedian.Value) : "-").PadRight(10) +
                    (s.ChangeMv.HasValue ? Sgn(s.ChangeMv.Value) : "-").PadRight(9) +
                    (s.ChargeEndDays > 0 ? F0(s.DeltaHighMax) : "-").PadRight(8) +
                    s.DaysPeak.ToString().PadRight(10) + cell.PadRight(26) + F0(s.TempMax).PadRight(6) +
                    s.Score.ToString().PadRight(7) + s.Grade);
            }
            sb.AppendLine();
            sb.AppendLine("Hinweis: Die Bewertung ist eine Orientierung auf Basis von Faustregeln für LiFePO4-Akkus. Sie ersetzt keine Kapazitätsmessung.");
            return sb.ToString();
        }
    }

    // ---------- Monatsbericht per E-Mail: einmal pro Monat, am 1. ab der eingestellten Uhrzeit ----------
    public static class MonthlyMail
    {
        private static string StatePath { get { return Path.Combine(Settings.Current.DataDir, "mail_sent_monthly.txt"); } }

        public static void CheckAndSend()
        {
            var c = Settings.Current;
            if (!c.MailSendMonthly || !Mail.Configured) return;
            if (DateTime.Now.Hour < c.MailDailyHour) return;

            string month = DateTime.Today.AddMonths(-1).ToString("yyyy-MM");
            string path = MonthlyAnalyzer.TextPath(month);
            if (!File.Exists(path)) return;
            try { if (File.Exists(StatePath) && File.ReadAllText(StatePath).Trim() == month) return; } catch { }

            string full = File.ReadAllText(path);
            int bad = 0;
            try
            {
                var st = JsonSerializer.Deserialize<List<MonthStat>>(File.ReadAllText(MonthlyAnalyzer.JsonPath(month)));
                if (st != null) bad = st.Count(s => s.Grade == "Auffällig" || s.Grade == "Kritisch");
            }
            catch { }
            string subject = "Pylontech Monatsbericht " + month + ": " + (bad == 0 ? "keine auffälligen Akkus" : bad + " Akku(s) auffällig");
            string body = full.Replace("\r\n", "\n").Replace("\n", "\r\n");
            string err = c.MailAttachReport ? Mail.Send(subject, body, "monatsbericht_" + month + ".txt", full) : Mail.Send(subject, body);
            if (err == null) { try { File.WriteAllText(StatePath, month); } catch { } }
            else Console.WriteLine("E-Mail (Monatsbericht) konnte nicht gesendet werden: " + err);
        }
    }
}
