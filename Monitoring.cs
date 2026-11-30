using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace PylontechDeluxe
{
    // ---------- Optional: Telegram ----------
    public static class Notifier
    {
        public static void Send(string text)
        {
            var cfg = Settings.Current;
            if (string.IsNullOrWhiteSpace(cfg.TelegramBotToken) || string.IsNullOrWhiteSpace(cfg.TelegramChatId)) return;
            if (text.Length > 3900) text = text.Substring(0, 3900);
            Task.Run(async () =>
            {
                try
                {
                    using (var c = new HttpClient())
                    {
                        var content = new FormUrlEncodedContent(new[]
                        {
                            new KeyValuePair<string, string>("chat_id", cfg.TelegramChatId),
                            new KeyValuePair<string, string>("text", text)
                        });
                        await c.PostAsync("https://api.telegram.org/bot" + cfg.TelegramBotToken + "/sendMessage", content);
                    }
                }
                catch (Exception ex) { Console.WriteLine("Telegram: " + ex.Message); }
            });
        }

        // ---------- E-Mail: Alarme werden gesammelt und gebündelt gesendet (z. B. 18 Akkus fallen gleichzeitig aus = 1 Mail) ----------
        public static int AlarmBatchSeconds = 60;
        private static readonly object _mailLock = new object();
        private static List<string> _pendingAlarms = new List<string>();
        private static System.Threading.Timer _flushTimer;

        /// <summary>Alarm sofort melden: Telegram (falls eingerichtet) und E-Mail (falls eingerichtet und gewünscht).</summary>
        public static void SendAlarm(string text)
        {
            Send(text);
            var c = Settings.Current;
            if (!c.MailSendAlarms || !Mail.Configured) return;
            lock (_mailLock)
            {
                _pendingAlarms.Add(text);
                if (_flushTimer == null)
                    _flushTimer = new System.Threading.Timer(_ => FlushAlarmMail(), null, AlarmBatchSeconds * 1000, System.Threading.Timeout.Infinite);
            }
        }

        public static void FlushAlarmMail()
        {
            List<string> items;
            lock (_mailLock)
            {
                items = _pendingAlarms;
                _pendingAlarms = new List<string>();
                if (_flushTimer != null) { _flushTimer.Dispose(); _flushTimer = null; }
            }
            if (items.Count == 0) return;
            string subject = items.Count == 1 ? items[0] : "[ALARM] Pylontech: " + items.Count + " Alarme";
            if (subject.Length > 120) subject = subject.Substring(0, 117) + "...";
            string body = string.Join("\r\n\r\n", items) + "\r\n\r\nDiese Nachricht wurde automatisch von PylonWatch gesendet.";
            string err = Mail.Send(subject, body);
            if (err != null) Console.WriteLine("E-Mail (Alarm) konnte nicht gesendet werden: " + err);
        }
    }

    // ---------- Tagesbericht per E-Mail: einmal pro Tag, ab der eingestellten Uhrzeit ----------
    public static class DailyMail
    {
        private static string StatePath { get { return Path.Combine(Settings.Current.DataDir, "mail_sent.txt"); } }

        public static void CheckAndSend()
        {
            var c = Settings.Current;
            if (!c.MailSendDaily || !Mail.Configured) return;
            if (DateTime.Now.Hour < c.MailDailyHour) return;

            DateTime day = DateTime.Today.AddDays(-1);
            string key = day.ToString("yyyy-MM-dd");
            string path = DailyAnalyzer.ReportPath(day);
            if (!File.Exists(path)) return;                       // für gestern gibt es keinen Bericht (keine Daten)
            try { if (File.Exists(StatePath) && File.ReadAllText(StatePath).Trim() == key) return; } catch { }

            string full = File.ReadAllText(path);
            var results = HealthEvaluator.Evaluate(DailyAnalyzer.LoadHistory(DateTime.Today, 60), day);
            int bad = results.Count(r => r.Findings.Any(f => f.Level >= 1));
            string subject = "Pylontech Tagesbericht " + key + ": " + (bad == 0 ? "alles unauffällig" : bad + " Akku(s) auffällig");
            string body = ReportBuilder.Digest(day, results) + "\r\n----------------------------------------\r\n\r\n" + full.Replace("\r\n", "\n").Replace("\n", "\r\n");

            string err = c.MailAttachReport ? Mail.Send(subject, body, "report_" + key + ".txt", full) : Mail.Send(subject, body);
            if (err == null)
            {
                try { File.WriteAllText(StatePath, key); } catch { }
            }
            else Console.WriteLine("E-Mail (Tagesbericht) konnte nicht gesendet werden: " + err);
        }
    }

    // ---------- Warnungen (Dashboard + alerts.csv + Konsole) ----------
    public static class AlertCenter
    {
        private static readonly object _lock = new object();
        private static readonly HashSet<string> _keys = new HashSet<string>();
        private static readonly List<AlertItem> _recent = new List<AlertItem>();
        private static bool _loaded = false;

        private static string FilePath { get { return Path.Combine(Settings.Current.DataDir, "alerts.csv"); } }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                string today = DateTime.Today.ToString("yyyy-MM-dd");
                var lines = File.ReadAllLines(FilePath);
                foreach (var line in lines.Skip(Math.Max(0, lines.Length - 200)))
                {
                    var p = line.Split(';');
                    if (p.Length < 5) continue;
                    int uid; int.TryParse(p[2], out uid);
                    if (p[0].StartsWith(today)) _keys.Add(today + "|" + uid + "|" + p[3]);
                    _recent.Insert(0, new AlertItem { Time = p[0], Level = p[1], Uid = uid, Label = Util.Label(uid), Code = p[3], Text = p[4] });
                }
                if (_recent.Count > 100) _recent.RemoveRange(100, _recent.Count - 100);
            }
            catch { }
        }

        // Pro Akku + Code nur einmal pro Tag
        public static void Raise(int level, int uid, string code, string text)
        {
            text = (text ?? "").Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ');
            string levelText = level >= 2 ? "ALARM" : "WARNUNG";
            AlertItem item;
            lock (_lock)
            {
                EnsureLoaded();
                string key = DateTime.Today.ToString("yyyy-MM-dd") + "|" + uid + "|" + code;
                if (!_keys.Add(key)) return;
                item = new AlertItem { Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Level = levelText, Uid = uid, Label = Util.Label(uid), Code = code, Text = text };
                _recent.Insert(0, item);
                if (_recent.Count > 100) _recent.RemoveAt(_recent.Count - 1);
                try { File.AppendAllText(FilePath, item.Time + ";" + levelText + ";" + uid + ";" + code + ";" + text + Environment.NewLine); } catch { }
            }
            Console.ForegroundColor = level >= 2 ? ConsoleColor.Red : ConsoleColor.Yellow;
            Console.WriteLine("[" + levelText + "] " + item.Label + ": " + text);
            Console.ResetColor();
            if (level >= 2) Notifier.SendAlarm("[" + levelText + "] Pylontech " + item.Label + ": " + text);
        }

        public static List<AlertItem> Recent(int n)
        {
            lock (_lock) { EnsureLoaded(); return _recent.Take(n).ToList(); }
        }
    }

    // ---------- Sofort-Überwachung bei jedem Poll ----------
    public static class LiveMonitor
    {
        private static readonly Dictionary<int, DateTime> _lastSeen = new Dictionary<int, DateTime>();

        public static void Check(List<Battery> all)
        {
            DateTime now = DateTime.Now;
            var cfg = Settings.Current;

            foreach (var b in all)
            {
                _lastSeen[b.Uid] = now;

                if (Util.IsAbnormal(b.VoltState) || Util.IsAbnormal(b.CurrState) || Util.IsAbnormal(b.TempState))
                    AlertCenter.Raise(2, b.Uid, "STATE", "BMS-Alarm: Spannung=" + b.VoltState + ", Strom=" + b.CurrState + ", Temp=" + b.TempState);

                double t = Math.Max(b.Temperature, b.CellTempMax);
                if (t >= cfg.TempAlarmC) AlertCenter.Raise(2, b.Uid, "TEMP_LIVE", "Temperatur " + t.ToString("F0") + " °C");
                else if (t >= cfg.TempWarnC) AlertCenter.Raise(1, b.Uid, "TEMP_LIVE", "Temperatur " + t.ToString("F0") + " °C");

                // Kälte beim Laden (Laden unter 0 °C schädigt LiFePO4-Zellen)
                if (b.Current > 0.5 && b.CellTempMin != 0)
                {
                    if (b.CellTempMin < cfg.ColdAlarmC) AlertCenter.Raise(2, b.Uid, "COLD_LIVE", "Laden bei nur " + b.CellTempMin.ToString("F0") + " °C Zelltemperatur");
                    else if (b.CellTempMin < cfg.ColdWarnC) AlertCenter.Raise(1, b.Uid, "COLD_LIVE", "Laden bei nur " + b.CellTempMin.ToString("F0") + " °C Zelltemperatur");
                }

                if (!b.CellsStale && b.Cells.Count >= 4 && b.CellDelta >= cfg.DeltaAlarmMv * 1.5)
                    AlertCenter.Raise(2, b.Uid, "DELTA_LIVE", "Zelldifferenz aktuell " + b.CellDelta.ToString("F0") + " mV bei SOC " + b.Soc + " %");
            }

            // Akku oder ganze Gruppe antwortet nicht mehr (> 15 Min.)
            foreach (var kv in _lastSeen.ToList())
            {
                if ((now - kv.Value).TotalMinutes < 15) continue;
                int group = kv.Key / 100;
                bool groupAlive = _lastSeen.Any(o => o.Key / 100 == group && (now - o.Value).TotalMinutes < 15);
                if (groupAlive) AlertCenter.Raise(2, kv.Key, "MISSING", "Akku antwortet seit über 15 Minuten nicht mehr");
                else AlertCenter.Raise(2, group * 100, "GROUP", "Gruppe " + group + " (Master) antwortet seit über 15 Minuten nicht mehr");
            }
        }
    }

    // ---------- Berichte ----------
    public static class ReportBuilder
    {
        public static string Build(DateTime day, List<BatterySummary> sums, List<HealthResult> results, InfoCards info = null)
        {
            var cfg = Settings.Current;
            var sb = new StringBuilder();
            sb.AppendLine("=== PYLONTECH TAGESBERICHT " + day.ToString("yyyy-MM-dd") + " ===");
            sb.AppendLine("Erstellt: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("Akkus mit Daten: " + sums.Count + " | Messintervall: " + cfg.SampleIntervalMinutes + " min");
            sb.AppendLine("Delta = Zellspannungs-Differenz in mV. 'Ladeende' = SOC >= " + cfg.HighSocThreshold + " %.");
            sb.AppendLine();
            foreach (var line in Summary(sums, results)) sb.AppendLine(line);
            sb.AppendLine();
            sb.AppendLine("Akku   Messg  Delta med/max  Delta Ladeende med/max  Delta Ruhe  Ausreißer-Zelle   SOC min-max  Temp max  Score  Bewertung");
            sb.AppendLine(new string('-', 140));
            foreach (var s in sums)
            {
                var r = results.FirstOrDefault(x => x.Uid == s.Uid);
                string hi = s.HighSocSamples > 0 ? s.DeltaHighSocMedian.ToString("F0", CultureInfo.InvariantCulture) + "/" + s.DeltaHighSocMax.ToString("F0", CultureInfo.InvariantCulture) : "-";
                string idle = s.IdleSamples > 0 ? s.DeltaIdleMedian.ToString("F0", CultureInfo.InvariantCulture) : "-";
                string outl = s.OutlierCell > 0 ? "Z" + s.OutlierCell + " (" + s.OutlierDevMv.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " mV)" : "-";
                sb.AppendLine(
                    Util.Label(s.Uid).PadRight(7) +
                    s.Samples.ToString().PadRight(7) +
                    (s.DeltaMedian.ToString("F0", CultureInfo.InvariantCulture) + "/" + s.DeltaMax.ToString("F0", CultureInfo.InvariantCulture)).PadRight(15) +
                    hi.PadRight(24) + idle.PadRight(12) + outl.PadRight(19) +
                    (s.SocMin + "-" + s.SocMax).PadRight(13) +
                    Math.Max(s.TempMax, s.CellTempMax).ToString("F0", CultureInfo.InvariantCulture).PadRight(10) +
                    (r != null ? r.Score.ToString() : "-").PadRight(7) +
                    (r != null ? r.Grade : "-"));
            }
            sb.AppendLine();
            if (info != null)
            {
                sb.AppendLine("INFO:");
                if (info.HasChargeEnd)
                    sb.AppendLine(" Ladeende-Spannung (" + info.ChargeEndDate + "): " + info.ChargeEndVoltage.ToString("F2", CultureInfo.InvariantCulture) + " V (" + info.CellVoltageEquivalent.ToString("F3", CultureInfo.InvariantCulture) + " V pro Zelle). Praxisempfehlung zur Schonung: ca. " + info.RecommendV.ToString("F1", CultureInfo.InvariantCulture) + " V. Schon ab 52,4 V können nach langer Teilladung einzelne Zellen davonlaufen.");
                if (info.DaysSinceHighSoc >= 0)
                    sb.AppendLine(" Letztes Ladeende: " + (info.DaysSinceHighSoc == 0 ? "am Berichtstag erreicht" : (info.DaysSinceHighSoc == 1 ? "vor 1 Tag" : "vor " + info.DaysSinceHighSoc + " Tagen")) + (info.GapBeforeLastHighSoc > 0 ? " (davor " + info.GapBeforeLastHighSoc + (info.GapBeforeLastHighSoc == 1 ? " Tag" : " Tage") + " ohne Ladeende)" : "") + ".");
                sb.AppendLine();
            }
            var bad = results.Where(r => r.Findings.Any(f => f.Level >= 1)).OrderBy(r => r.Score).ToList();
            if (bad.Count == 0) sb.AppendLine("Keine Auffälligkeiten.");
            else
            {
                sb.AppendLine("AUFFÄLLIGKEITEN:");
                foreach (var r in bad)
                {
                    sb.AppendLine(" " + Util.Label(r.Uid) + " (Score " + r.Score + ", " + r.Grade + ")");
                    foreach (var f in r.Findings) sb.AppendLine("   - " + (f.Level >= 2 ? "[ALARM] " : f.Level == 0 ? "[Info] " : "") + f.Text);
                    if (!string.IsNullOrEmpty(r.Advice)) sb.AppendLine("   Empfehlung: " + r.Advice);
                }
            }
            var infoOnly = results.Where(r => r.Findings.Count > 0 && !r.Findings.Any(f => f.Level >= 1)).ToList();
            if (infoOnly.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("HINWEISE (ohne Bewertung):");
                foreach (var r in infoOnly)
                    foreach (var f in r.Findings) sb.AppendLine(" " + Util.Label(r.Uid) + ": " + f.Text);
            }
            sb.AppendLine();
            foreach (var line in Legend()) sb.AppendLine(line);
            return sb.ToString();
        }

        /// <summary>Kurzfassung in Alltagssprache: das Wichtigste auf einen Blick.</summary>
        public static List<string> Summary(List<BatterySummary> sums, List<HealthResult> results)
        {
            var cfg = Settings.Current;
            var inv = CultureInfo.InvariantCulture;
            var l = new List<string>();
            l.Add("KURZFASSUNG");
            if (sums.Count == 0 || results.Count == 0) { l.Add(" - Noch keine Auswertung möglich (keine Messdaten)."); return l; }

            var attention = results.Where(r => r.Findings.Any(f => f.Level >= 1) || r.Grade != "Gut").OrderBy(r => r.Score).ToList();
            if (attention.Count == 0)
                l.Add(" - Ergebnis: Alle " + results.Count + " Akkus sind unauffällig (Bewertung Gut). Du musst nichts tun.");
            else
                l.Add(" - Ergebnis: " + (results.Count - attention.Count) + " von " + results.Count + " Akkus sind unauffällig. Aufmerksamkeit brauchen: " +
                      string.Join(", ", attention.Select(r => Util.Label(r.Uid) + " (" + r.Grade + ")")) + ". Die Einzelheiten stehen weiter unten unter AUFFÄLLIGKEITEN.");

            var ce = sums.Where(s => s.HighSocSamples > 0).ToList();
            if (ce.Count == 0)
                l.Add(" - Ladeende: In diesem Zeitraum ist kein Akku voll geworden (SOC >= " + cfg.HighSocThreshold + " %). Deshalb stehen in der Spalte 'Delta Ladeende' Striche. Das ist kein Fehler.");
            else
            {
                double med = Util.Median(ce.Select(s => s.DeltaHighSocMedian).ToList());
                var peak = ce.OrderByDescending(s => s.DeltaHighSocMax).First();
                l.Add(" - Ladeende: " + ce.Count + " von " + sums.Count + " Akkus wurden voll. Typische Zelldifferenz dort " + med.ToString("F0", inv) + " mV, höchste Spitze " +
                      peak.DeltaHighSocMax.ToString("F0", inv) + " mV (" + Util.Label(peak.Uid) + "). Normal sind Werte bis " + cfg.DeltaWarnMv.ToString("F0", inv) + " mV.");
            }

            var mx = sums.OrderByDescending(s => s.DeltaMax).First();
            l.Add(" - Größte Zelldifferenz aller Messungen: " + mx.DeltaMax.ToString("F0", inv) + " mV bei " + Util.Label(mx.Uid) + ". Außerhalb des Ladeendes sagt dieser Wert wenig über den Zustand aus.");
            double t = sums.Max(s => Math.Max(s.TempMax, s.CellTempMax));
            l.Add(" - Höchste Temperatur: " + t.ToString("F0", inv) + " °C (Warnung ab " + cfg.TempWarnC.ToString("F0", inv) + " °C).");
            return l;
        }

        /// <summary>Erklärung der Spalten, am Ende jedes Berichts.</summary>
        public static List<string> Legend()
        {
            var cfg = Settings.Current;
            return new List<string>
            {
                "SO LIEST DU DIE TABELLE",
                " Akku             G1-3 bedeutet Gruppe 1, Akku 3.",
                " Messg            Anzahl der Messungen in diesem Zeitraum.",
                " Delta med/max    Unterschied zwischen der höchsten und der niedrigsten Zelle eines Akkus in mV. Erst der typische Wert (Median),",
                "                  dann der höchste Wert. Kleine Werte sind gut.",
                " Delta Ladeende   Dasselbe, aber nur bei vollem Akku (SOC >= " + cfg.HighSocThreshold + " %). Ein Strich heißt: in diesem Zeitraum nicht voll geworden.",
                "                  Das ist der wichtigste Wert. Normal sind bis " + cfg.DeltaWarnMv.ToString("F0", CultureInfo.InvariantCulture) + " mV.",
                " Delta Ruhe       Typischer Unterschied, wenn kaum Strom fließt (bis 1 A).",
                " Ausreißer-Zelle  Die Zelle, die im Mittel am stärksten vom Durchschnitt der anderen abweicht. Plus = zu hoch, Minus = zu tief, in mV.",
                "                  Werte unter etwa 15 mV sind normal.",
                " SOC min-max      Ladestand-Bereich (in %), bei dem gemessen wurde.",
                " Temp max         Höchste Temperatur in °C.",
                " Score            Note von 0 bis 100. Bewertung: Gut ab 85, Beobachten ab 70, Auffällig ab 50, darunter Kritisch."
            };
        }

        public static string Digest(DateTime day, List<HealthResult> results)
        {
            int ok = results.Count(r => !r.Findings.Any(f => f.Level >= 1));
            var sb = new StringBuilder();
            sb.AppendLine("Pylontech Tagesbericht " + day.ToString("yyyy-MM-dd") + ": " + results.Count + " Akkus, " + ok + " ohne Auffälligkeiten.");
            foreach (var r in results.Where(r => r.Findings.Any(f => f.Level >= 1)).OrderBy(r => r.Score).Take(10))
                sb.AppendLine(Util.Label(r.Uid) + " (Score " + r.Score + "): " + string.Join("; ", r.Findings.Where(f => f.Level >= 1).Select(f => f.Text)));
            return sb.ToString();
        }
    }

    // ---------- Hintergrund-Jobs ----------
    public static class HealthStore
    {
        public static List<HealthResult> Latest = new List<HealthResult>();
        public static InfoCards Info = new InfoCards();
        public static DateTime Updated = DateTime.MinValue;
    }

    public static class BackgroundJobs
    {
        public static void Start() { Task.Run(Loop); }

        private static async Task Loop()
        {
            await Task.Delay(5000);
            DateTime lastEval = DateTime.MinValue;
            while (true)
            {
                try
                {
                    // Abgeschlossene Tage zusammenfassen (auch nachträglich, falls der PC aus war)
                    var finished = DailyAnalyzer.EnsureDailySummaries();
                    if (finished.Contains(DateTime.Today.AddDays(-1)))
                    {
                        var d = DateTime.Today.AddDays(-1);
                        var hist = DailyAnalyzer.LoadHistory(DateTime.Today, 60);
                        Notifier.Send(ReportBuilder.Digest(d, HealthEvaluator.Evaluate(hist, d)));
                    }

                    if ((DateTime.Now - lastEval).TotalMinutes >= 30)
                    {
                        RunEvaluation();
                        lastEval = DateTime.Now;
                    }

                    DailyMail.CheckAndSend();
                    MonthlyAnalyzer.EnsureMonthlyReports();
                    MonthlyMail.CheckAndSend();
                }
                catch (Exception ex) { Console.WriteLine("Auswertung: " + ex.Message); }
                await Task.Delay(TimeSpan.FromMinutes(1));
            }
        }

        public static List<HealthResult> Evaluate()
        {
            var all = DailyAnalyzer.LoadHistory(DateTime.Today, 60);
            all.AddRange(DailyAnalyzer.Analyze(DateTime.Today));
            HealthStore.Info = HealthEvaluator.BuildInfo(all);
            return HealthEvaluator.Evaluate(all);
        }

        public static void RunEvaluation()
        {
            var results = Evaluate();
            HealthStore.Latest = results;
            HealthStore.Updated = DateTime.Now;
            foreach (var r in results)
                foreach (var f in r.Findings)
                    if (f.Level >= 1) AlertCenter.Raise(f.Level, r.Uid, f.Code, f.Text);   // Level 0 = reine Info, keine Warnung
        }

        // Live-Bericht für "heute" (Dashboard-Link)
        public static string LiveReport()
        {
            var sums = DailyAnalyzer.Analyze(DateTime.Today);
            var all = DailyAnalyzer.LoadHistory(DateTime.Today, 60).Concat(sums).ToList();
            return ReportBuilder.Build(DateTime.Today, sums, HealthEvaluator.Evaluate(all), HealthEvaluator.BuildInfo(all));
        }
    }
}
