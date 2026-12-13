using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PylontechDeluxe
{
    /// <summary>
    /// BMS-schonender Zustandsautomat für die optionale Zelldrift-Studie im mittleren SOC-Bereich.
    /// - Bestätigung: erst nach 2 aufeinanderfolgenden Messungen >= Schwellwert (filtert kurze Lastspitzen).
    /// - Hysterese: schaltet erst ab, wenn die Differenz mindestens 10 Minuten unter (Schwelle - 2 mV) liegt.
    /// - Zeit-Deckel: nach DriftFocusMaxMinutes greift eine Pause (Cooldown) bis zur Entspannung oder bis zum nächsten Tag.
    /// </summary>
    public static class DriftFocusTracker
    {
        private class FocusState
        {
            public int ConfirmHits;
            public bool Active;
            public DateTime ActiveSince;
            public DateTime? BelowSince;
            public bool Cooldown;
            public DateTime CooldownDay;
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, FocusState> _states = new Dictionary<string, FocusState>();
        private static readonly TimeSpan HysteresisDuration = TimeSpan.FromMinutes(10);

        public static void Reset()
        {
            lock (_lock) { _states.Clear(); }
        }

        public static bool IsAnyActive
        {
            get
            {
                if (!Settings.Current.DriftFocusEnabled) return false;
                lock (_lock) { return _states.Values.Any(s => s.Active); }
            }
        }

        public static bool IsBatteryActive(int uid)
        {
            if (!Settings.Current.DriftFocusEnabled) return false;
            lock (_lock)
            {
                FocusState st;
                return (_states.TryGetValue("system", out st) && st.Active)
                    || (_states.TryGetValue("b" + uid, out st) && st.Active);
            }
        }

        public static bool IsBatteryInCooldown(int uid, int soc, DateTime now)
        {
            var cfg = Settings.Current;
            if (!cfg.DriftFocusEnabled) return true;
            lock (_lock)
            {
                FocusState st;
                if (!_states.TryGetValue("b" + uid, out st) || !st.Cooldown) return false;
                if (st.CooldownDay != now.Date || soc < cfg.DriftFocusMinSoc - 1 || soc > cfg.DriftFocusMaxSoc + 1)
                {
                    st.Cooldown = false;
                    return false;
                }
                return true;
            }
        }

        public static string StatusText
        {
            get
            {
                var cfg = Settings.Current;
                if (!cfg.DriftFocusEnabled) return "aus";
                lock (_lock)
                {
                    var act = _states.Values.Where(s => s.Active).OrderBy(s => s.ActiveSince).FirstOrDefault();
                    if (act != null)
                        return "AKTIV seit " + act.ActiveSince.ToString("HH:mm") + " (Takt " + cfg.DriftFocusIntervalSeconds + " s, Deckel " + cfg.DriftFocusMaxMinutes + " Min)";
                    if (_states.Values.Any(s => s.Cooldown && s.CooldownDay == DateTime.Today))
                        return "Pause (Zeit-Deckel von " + cfg.DriftFocusMaxMinutes + " Min erreicht)";
                    return "bereit (ab " + cfg.DriftFocusDeltaMv.ToString("F0", CultureInfo.InvariantCulture) + " mV bei " + cfg.DriftFocusMinSoc + "–" + cfg.DriftFocusMaxSoc + " % SOC)";
                }
            }
        }

        public static bool CheckSystem(int soc, double? deltaMv, DateTime now)
        {
            return CheckKey("system", soc, deltaMv, now);
        }

        public static bool CheckBattery(int uid, int soc, double deltaMv, DateTime now)
        {
            return CheckKey("b" + uid, soc, deltaMv, now);
        }

        private static bool CheckKey(string key, int soc, double? deltaMv, DateTime now)
        {
            var cfg = Settings.Current;
            if (!cfg.DriftFocusEnabled) return false;

            lock (_lock)
            {
                FocusState st;
                if (!_states.TryGetValue(key, out st)) { st = new FocusState(); _states[key] = st; }

                bool inSoc = soc >= cfg.DriftFocusMinSoc && soc <= cfg.DriftFocusMaxSoc;
                bool inSocLoose = soc >= cfg.DriftFocusMinSoc - 1 && soc <= cfg.DriftFocusMaxSoc + 1;
                double lowThreshold = Math.Max(0.0, cfg.DriftFocusDeltaMv - 2.0);

                // Neuer Tag oder SOC-Bereich verlassen -> Cooldown zurücksetzen
                if (st.Cooldown && (st.CooldownDay != now.Date || !inSocLoose || (deltaMv.HasValue && deltaMv.Value < lowThreshold)))
                    st.Cooldown = false;

                if (!deltaMv.HasValue)
                {
                    if (st.Active && !inSocLoose)
                    {
                        st.Active = false;
                        st.ConfirmHits = 0;
                        st.BelowSince = null;
                    }
                    return st.Active;
                }

                double d = deltaMv.Value;

                if (st.Active)
                {
                    // BMS-Zeitdeckel prüfen
                    if (cfg.DriftFocusMaxMinutes > 0 && (now - st.ActiveSince).TotalMinutes >= cfg.DriftFocusMaxMinutes)
                    {
                        st.Active = false;
                        st.ConfirmHits = 0;
                        st.BelowSince = null;
                        st.Cooldown = true;
                        st.CooldownDay = now.Date;
                        Console.WriteLine("[" + now.ToString("HH:mm:ss") + "] Drift-Fokus (" + key + "): Zeit-Deckel (" + cfg.DriftFocusMaxMinutes + " Min) erreicht, schalte auf Sparmodus.");
                        return false;
                    }

                    // SOC-Bereich verlassen
                    if (!inSocLoose)
                    {
                        st.Active = false;
                        st.ConfirmHits = 0;
                        st.BelowSince = null;
                        Console.WriteLine("[" + now.ToString("HH:mm:ss") + "] Drift-Fokus (" + key + ") beendet (SOC " + soc + " % außerhalb des Bereichs).");
                        return false;
                    }

                    // Hysterese (10 Min Nachlauf unter Schwelle - 2 mV)
                    if (d < lowThreshold)
                    {
                        if (!st.BelowSince.HasValue) st.BelowSince = now;
                        else if (now - st.BelowSince.Value >= HysteresisDuration)
                        {
                            st.Active = false;
                            st.ConfirmHits = 0;
                            st.BelowSince = null;
                            Console.WriteLine("[" + now.ToString("HH:mm:ss") + "] Drift-Fokus (" + key + ") beendet (Differenz stabil unter " + lowThreshold.ToString("F0", CultureInfo.InvariantCulture) + " mV).");
                            return false;
                        }
                    }
                    else
                    {
                        st.BelowSince = null;
                    }
                    return true;
                }

                // Nicht aktiv: Einschaltbedingung prüfen
                if (st.Cooldown || !inSoc)
                {
                    st.ConfirmHits = 0;
                    return false;
                }

                if (d >= cfg.DriftFocusDeltaMv)
                {
                    st.ConfirmHits++;
                    if (st.ConfirmHits >= 2)
                    {
                        st.Active = true;
                        st.ActiveSince = now;
                        st.BelowSince = null;
                        st.ConfirmHits = 0;
                        Console.WriteLine("[" + now.ToString("HH:mm:ss") + "] Drift-Fokus (" + key + ") GESTARTET: Delta " + d.ToString("F0", CultureInfo.InvariantCulture) + " mV bei SOC " + soc + " %.");
                        return true;
                    }
                }
                else
                {
                    st.ConfirmHits = 0;
                }
                return false;
            }
        }
    }

    /// <summary>
    /// Hält pro Akku die letzten 10 frischen Messungen als Vorlauf im RAM
    /// und schreibt bei aktivem Drift-Fokus nach data/drift/drift_JJJJ-MM-TT.csv.
    /// </summary>
    public static class DriftRecorder
    {
        private class BufferedRow
        {
            public DateTime Time;
            public string Line;
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<int, Queue<BufferedRow>> _preBuffer = new Dictionary<int, Queue<BufferedRow>>();
        private static readonly Dictionary<int, DateTime> _lastWrite = new Dictionary<int, DateTime>();

        private static readonly string Header =
            "time;group;id;device;firmware;soc;voltage;current;temp;cellTempMin;cellTempMax;cellMin;cellMax;deltaMv;status;balCells;" +
            string.Join(";", Enumerable.Range(1, 16).Select(i => "c" + i));

        public static string Dir { get { return Path.Combine(Settings.Current.DataDir, "drift"); } }
        public static string PathFor(DateTime d) { return Path.Combine(Dir, "drift_" + d.ToString("yyyy-MM-dd") + ".csv"); }

        public static List<string> AvailableDates()
        {
            var list = new List<string>();
            if (!Directory.Exists(Dir)) return list;
            foreach (var f in Directory.GetFiles(Dir, "drift_*.csv"))
            {
                string n = Path.GetFileNameWithoutExtension(f).Substring(6);
                if (n.Length == 10) list.Add(n);
            }
            list.Sort(StringComparer.Ordinal);
            list.Reverse();
            return list;
        }

        private static string F(double v, string fmt) { return v.ToString(fmt, CultureInfo.InvariantCulture); }
        private static string Clean(string s) { return (s ?? "").Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ').Trim(); }

        private static string FormatRow(Battery b, DateTime ts)
        {
            var sb = new StringBuilder();
            sb.Append(ts.ToString("yyyy-MM-dd HH:mm:ss")).Append(';')
              .Append(b.Group).Append(';').Append(b.Id).Append(';')
              .Append(Clean(b.DeviceName)).Append(';').Append(Clean(b.Firmware)).Append(';')
              .Append(b.Soc).Append(';')
              .Append(F(b.Voltage, "F3")).Append(';').Append(F(b.Current, "F2")).Append(';')
              .Append(F(b.Temperature, "F1")).Append(';').Append(F(b.CellTempMin, "F1")).Append(';').Append(F(b.CellTempMax, "F1")).Append(';')
              .Append(F(b.CellMin, "F3")).Append(';').Append(F(b.CellMax, "F3")).Append(';').Append(F(b.CellDelta, "F0")).Append(';')
              .Append(Clean(b.Status)).Append(';').Append(Util.FormatBalMask(b.BalancingMask));
            for (int i = 0; i < 16; i++)
            {
                sb.Append(';');
                double v;
                if (b.Cells.TryGetValue(i, out v)) sb.Append(F(v, "F3"));
            }
            return sb.ToString();
        }

        public static void Process(List<Battery> batteries, bool systemFocusActive)
        {
            if (batteries == null || batteries.Count == 0 || !Settings.Current.DriftFocusEnabled) return;
            DateTime now = DateTime.Now;
            int minSec = Math.Max(15, Settings.Current.DriftFocusIntervalSeconds - 5);

            try
            {
                var sb = new StringBuilder();
                lock (_lock)
                {
                    foreach (var b in batteries)
                    {
                        if (b.CellsStale || b.Cells.Count < 4) continue;
                        DateTime ts = b.CellsTime > DateTime.MinValue ? b.CellsTime : now;
                        string row = FormatRow(b, ts);
                        bool active = systemFocusActive || DriftFocusTracker.IsBatteryActive(b.Uid);

                        if (!active)
                        {
                            Queue<BufferedRow> q;
                            if (!_preBuffer.TryGetValue(b.Uid, out q)) { q = new Queue<BufferedRow>(); _preBuffer[b.Uid] = q; }
                            if (q.Count == 0 || (ts - q.Last().Time).TotalSeconds >= 25)
                            {
                                q.Enqueue(new BufferedRow { Time = ts, Line = row });
                                while (q.Count > 10) q.Dequeue();
                            }
                            continue;
                        }

                        // Aktiv: zuerst eventuellen Vorlauf aus dem RAM ausschreiben
                        Queue<BufferedRow> pre;
                        if (_preBuffer.TryGetValue(b.Uid, out pre) && pre.Count > 0)
                        {
                            while (pre.Count > 0)
                            {
                                var item = pre.Dequeue();
                                if (item.Time.Date == now.Date && (now - item.Time).TotalMinutes <= 25)
                                    sb.Append(item.Line).Append(Environment.NewLine);
                            }
                        }

                        DateTime last;
                        if (_lastWrite.TryGetValue(b.Uid, out last) && (now - last).TotalSeconds < minSec) continue;
                        sb.Append(row).Append(Environment.NewLine);
                        _lastWrite[b.Uid] = now;
                    }

                    if (sb.Length == 0) return;
                    Directory.CreateDirectory(Dir);
                    string path = PathFor(now);
                    if (!File.Exists(path)) File.AppendAllText(path, Header + Environment.NewLine);
                    File.AppendAllText(path, sb.ToString());
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Drift-Aufzeichnung fehlgeschlagen: " + ex.Message);
            }
        }
    }
}
