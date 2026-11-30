using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PylontechDeluxe
{
    /// <summary>
    /// Bewertet jeden Akku anhand seines Verlaufs (Score 0-100) und erzeugt Auffälligkeiten.
    /// Kriterien (festgelegt mit dem Anwender):
    ///  - Zelldifferenz am Ladeende (SOC >= Schwelle, jede Messung): bis 30 mV normal, darüber auffällig, ab 80 mV Alarm
    ///  - Trend und dauerhaft auffällige Einzelzelle: VORLÄUFIGE Regeln, in den ersten 28 Tagen ohne Einfluss auf den Score
    ///  - zu hohe und zu tiefe Einzelzelle werden gleich behandelt
    ///  - SOH: nur Nebeninformation, keine Bewertung
    ///  - Temperatur: Hinweis > 40 °C, Warnung ab 45 °C, Alarm ab 50 °C, Kälte beim Laden
    ///  - Ladeende-Spannung und Tage seit dem letzten Ladeende: nur Infokarten, ohne Einfluss auf den Score
    /// </summary>
    public static class HealthEvaluator
    {
        private static DateTime D(string s)
        {
            return DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static string AdviceFor(string grade)
        {
            switch (grade)
            {
                case "Beobachten": return "Weiter beobachten.";
                case "Auffällig": return "Weiter beobachten und merken.";
                case "Kritisch": return "Hersteller bzw. Händler kontaktieren. Vorher die Historie des Akkus (Log, Statistik) mit BatteryView oder dem PylontechInspector auslesen.";
                default: return "";
            }
        }

        /// <param name="asOf">Bezugstag für "Tage seit dem letzten Ladeende" (Standard: heute; für Tagesberichte der Berichtstag)</param>
        public static List<HealthResult> Evaluate(List<BatterySummary> all, DateTime? asOf = null)
        {
            var cfg = Settings.Current;
            DateTime today = (asOf ?? DateTime.Today).Date;
            var results = new List<HealthResult>();
            var byUid = all.GroupBy(s => s.Uid)
                           .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Date, StringComparer.Ordinal).ToList());

            // 1) Aktuellen Zelldifferenz-Wert (Median der letzten 7 Tage) je Akku bestimmen
            var recentMap = new Dictionary<int, double>();
            var info = new Dictionary<int, Tuple<double?, double?, bool>>(); // recent, baseline, useHigh
            foreach (var kv in byUid)
            {
                var series = kv.Value;
                var recentDays = series.Skip(Math.Max(0, series.Count - 7)).ToList();
                var older = series.Take(Math.Max(0, series.Count - 7)).ToList();
                older = older.Skip(Math.Max(0, older.Count - 30)).ToList();

                bool useHigh = recentDays.Any(s => s.HighSocSamples >= 3);
                Func<BatterySummary, double?> metric = s =>
                    useHigh ? (s.HighSocSamples >= 3 ? (double?)s.DeltaHighSocMedian : null) : (double?)s.DeltaMedian;

                var rv = recentDays.Select(metric).Where(v => v.HasValue).Select(v => v.Value).ToList();
                var bv = older.Select(metric).Where(v => v.HasValue).Select(v => v.Value).ToList();

                double? recent = rv.Count > 0 ? (double?)Util.Median(rv) : null;
                double? baseline = bv.Count >= 5 && rv.Count >= 2 ? (double?)Util.Median(bv) : null;
                info[kv.Key] = Tuple.Create(recent, baseline, useHigh);
                if (recent.HasValue) recentMap[kv.Key] = recent.Value;
            }
            double fleetMedian = recentMap.Count >= 3 ? Util.Median(recentMap.Values.ToList()) : double.NaN;

            // 2) Bewertung je Akku
            foreach (var kv in byUid.OrderBy(k => k.Key))
            {
                var series = kv.Value;
                var last = series.Last();
                var r = new HealthResult { Uid = kv.Key, Group = last.Group, Id = last.Id, Soh = last.Soh, Cycles = last.Cycles };
                var t = info[kv.Key];
                double? recent = t.Item1, baseline = t.Item2;
                r.Basis = t.Item3 ? "SOC>=" + cfg.HighSocThreshold + "%" : "alle Daten";
                r.OutlierCell = last.OutlierCell;
                r.OutlierDevMv = last.OutlierDevMv;
                double score = 100;

                // Wie lange wird dieser Akku schon aufgezeichnet? Die vorläufigen Regeln zählen erst nach TrendPreliminaryDays.
                int spanDays = (D(last.Date) - D(series.First().Date)).Days + 1;
                bool prelimCounts = spanDays >= cfg.TrendPreliminaryDays;
                string prelimNote = prelimCounts ? " (vorläufige Schwelle)" : " (vorläufige Schwelle, noch ohne Einfluss auf den Score)";

                // a) Zelldifferenz: bis zur Warnschwelle (30 mV) normal; darüber Abzug, der bis zum Alarmwert deutlich ansteigt
                if (recent.HasValue)
                {
                    r.RecentDeltaMv = Math.Round(recent.Value, 1);
                    if (recent.Value > cfg.DeltaWarnMv)
                    {
                        double pen = 5 + (recent.Value - cfg.DeltaWarnMv) / (cfg.DeltaAlarmMv - cfg.DeltaWarnMv) * 40;
                        score -= Math.Min(60, pen);
                    }
                    if (recent.Value >= cfg.DeltaAlarmMv)
                        r.Findings.Add(new Finding { Code = "DELTA", Level = 2, Text = "Zelldifferenz " + recent.Value.ToString("F0") + " mV (" + r.Basis + ") über Alarmwert " + cfg.DeltaAlarmMv + " mV" });
                    else if (recent.Value > cfg.DeltaWarnMv)
                        r.Findings.Add(new Finding { Code = "DELTA", Level = 1, Text = "Zelldifferenz " + recent.Value.ToString("F0") + " mV (" + r.Basis + ") über " + cfg.DeltaWarnMv + " mV (normal bis " + cfg.DeltaWarnMv + " mV)" });
                }

                // b) Entwicklung (vorläufig)
                r.Trend = "-";
                if (recent.HasValue && baseline.HasValue)
                {
                    r.BaselineDeltaMv = Math.Round(baseline.Value, 1);
                    double diff = recent.Value - baseline.Value;
                    double tol = Math.Max(5, 0.2 * baseline.Value);
                    r.Trend = diff > tol ? "steigend" : (diff < -tol ? "fallend" : "stabil");
                    if (diff >= 10 && diff >= 0.3 * baseline.Value)
                    {
                        if (prelimCounts) score -= Math.Min(20, diff / 2);
                        r.Findings.Add(new Finding { Code = "TREND", Level = 1, Text = "Zelldifferenz steigt: " + baseline.Value.ToString("F0") + " mV (Vormonat) -> " + recent.Value.ToString("F0") + " mV (letzte 7 Tage)" + prelimNote });
                    }
                }

                // c) Vergleich mit den anderen Akkus
                if (recent.HasValue && !double.IsNaN(fleetMedian) && recent.Value >= 1.8 * fleetMedian && recent.Value - fleetMedian >= 15)
                {
                    score -= 10;
                    r.Findings.Add(new Finding { Code = "FLEET", Level = 1, Text = "Deutlich schlechter als die anderen Akkus (" + recent.Value.ToString("F0") + " mV vs. Median " + fleetMedian.ToString("F0") + " mV)" });
                }

                // d) Dauerhaft auffällige Einzelzelle, zu hoch UND zu tief gleich behandelt (vorläufig)
                var l3 = series.Skip(Math.Max(0, series.Count - 3)).ToList();
                var sameCell = l3.Where(s => s.OutlierCell > 0 && s.OutlierCell == last.OutlierCell && s.OutlierShare >= 0.7 && Math.Abs(s.OutlierDevMv) >= 20).ToList();
                if (last.OutlierCell > 0 && sameCell.Count >= 2)
                {
                    if (prelimCounts) score -= 10;
                    r.Findings.Add(new Finding { Code = "WEAK_CELL", Level = 1, Text = "Zelle " + last.OutlierCell + " weicht dauerhaft um " + Math.Abs(last.OutlierDevMv).ToString("F0") + " mV vom Mittel ab (" + (last.OutlierDevMv < 0 ? "zu tief" : "zu hoch") + ")" + prelimNote });
                }

                // e) SOH: nur Nebeninformation, KEINE Bewertung
                var sohList = series.Where(s => s.Soh > 0).ToList();
                if (sohList.Count > 0) r.Soh = sohList.Last().Soh;

                // f) Temperatur (letzte 3 Tage): Hinweis > 40, Warnung ab 45, Alarm ab 50 °C
                double tmax = l3.Max(s => Math.Max(s.TempMax, s.CellTempMax));
                if (tmax >= cfg.TempAlarmC) { score -= 15; r.Findings.Add(new Finding { Code = "TEMP", Level = 2, Text = "Temperatur bis " + tmax.ToString("F0") + " °C (Alarm ab " + cfg.TempAlarmC + " °C, darüber schaltet der Akku ab)" }); }
                else if (tmax >= cfg.TempWarnC) { score -= 5; r.Findings.Add(new Finding { Code = "TEMP", Level = 1, Text = "Temperatur bis " + tmax.ToString("F0") + " °C" }); }
                else if (tmax >= cfg.TempInfoC) { r.Findings.Add(new Finding { Code = "TEMP_INFO", Level = 0, Text = "Temperatur bis " + tmax.ToString("F0") + " °C (über dem optimalen Bereich bis " + cfg.TempInfoC + " °C)" }); }

                // g) Kälte beim Laden (letzte 3 Tage)
                var colds = l3.Where(s => s.ColdChargeMin.HasValue).Select(s => s.ColdChargeMin.Value).ToList();
                if (colds.Count > 0)
                {
                    double cmin = colds.Min();
                    if (cmin < cfg.ColdAlarmC) { score -= 15; r.Findings.Add(new Finding { Code = "COLD", Level = 2, Text = "Beim Laden nur " + cmin.ToString("F0") + " °C Zelltemperatur (Laden unter " + cfg.ColdAlarmC + " °C kann die Zellen schädigen)" }); }
                    else if (cmin < cfg.ColdWarnC) { score -= 5; r.Findings.Add(new Finding { Code = "COLD", Level = 1, Text = "Beim Laden nur " + cmin.ToString("F0") + " °C Zelltemperatur" }); }
                }

                // h) BMS-Alarmzustände am letzten Tag
                if (last.AlarmSamples > 0)
                {
                    score -= 10;
                    r.Findings.Add(new Finding { Code = "ALARM_STATE", Level = 1, Text = "BMS meldete Alarmzustände (" + last.AlarmSamples + " Messungen am " + last.Date + ")" });
                }

                // i) Ladeende-Historie: nur Info. Messungen nach langer Teilladung zählen vorerst normal in den Score.
                var hiDays = series.Where(s => s.HighSocSamples > 0).ToList();
                if (hiDays.Count > 0)
                {
                    DateTime lastHi = D(hiDays.Last().Date);
                    r.DaysSinceHighSoc = Math.Max(0, (today - lastHi).Days);
                    if (hiDays.Count >= 2)
                    {
                        // Tage OHNE Ladeende zwischen den beiden Ladeende-Tagen (13. und 15. = 1 Tag)
                        r.GapBeforeLastHighSoc = Math.Max(0, (lastHi - D(hiDays[hiDays.Count - 2].Date)).Days - 1);
                        if (r.GapBeforeLastHighSoc >= cfg.LongPartialChargeDays)
                            r.Findings.Add(new Finding { Code = "AFTER_PARTIAL", Level = 0, Text = "Letztes Ladeende (" + hiDays.Last().Date + ") kam nach " + r.GapBeforeLastHighSoc + " Tagen ohne Ladeende (Teilladung): die Zelldifferenz kann durch fehlendes Balancing erhöht sein" });
                    }
                    if (r.DaysSinceHighSoc >= cfg.LongPartialChargeDays)
                        r.Findings.Add(new Finding { Code = "NO_FULL", Level = 0, Text = "Seit " + r.DaysSinceHighSoc + " Tagen kein Ladeende (SOC >= " + cfg.HighSocThreshold + " %) erreicht" });
                }

                r.Score = (int)Math.Round(Math.Max(0, Math.Min(100, score)));
                r.Grade = r.Score >= 85 ? "Gut" : r.Score >= 70 ? "Beobachten" : r.Score >= 50 ? "Auffällig" : "Kritisch";
                r.Advice = AdviceFor(r.Grade);
                results.Add(r);
            }
            return results;
        }

        /// <summary>Infokarten: Ladeende-Spannung und Tage seit dem letzten Ladeende (ohne Einfluss auf den Score).</summary>
        public static InfoCards BuildInfo(List<BatterySummary> all, DateTime? asOf = null)
        {
            var cfg = Settings.Current;
            DateTime today = (asOf ?? DateTime.Today).Date;
            var card = new InfoCards { RecommendV = cfg.ChargeEndRecommendV, LongPartialDays = cfg.LongPartialChargeDays };

            var withV = all.Where(s => s.VoltHighSocMax > 0).ToList();
            if (withV.Count > 0)
            {
                string latest = withV.Max(s => s.Date);
                var volts = withV.Where(s => s.Date == latest).Select(s => s.VoltHighSocMax).ToList();
                card.HasChargeEnd = true;
                card.ChargeEndDate = latest;
                card.ChargeEndVoltage = Math.Round(Util.Median(volts), 2);
                card.CellVoltageEquivalent = Math.Round(card.ChargeEndVoltage / 15.0, 3);
                card.Gentle = card.ChargeEndVoltage <= cfg.ChargeEndRecommendV + 0.001;
            }

            var hiDates = all.Where(s => s.HighSocSamples > 0).Select(s => s.Date).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (hiDates.Count > 0)
            {
                DateTime lastHi = D(hiDates.Last());
                card.DaysSinceHighSoc = Math.Max(0, (today - lastHi).Days);
                if (hiDates.Count >= 2) card.GapBeforeLastHighSoc = Math.Max(0, (lastHi - D(hiDates[hiDates.Count - 2])).Days - 1);
            }
            return card;
        }
    }
}
