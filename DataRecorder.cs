using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PylontechDeluxe
{
    /// <summary>
    /// Speichert pro Akku höchstens alle SampleIntervalMinutes eine Zeile mit FRISCH gelesenen Zellwerten
    /// in data/samples/samples_JJJJ-MM-TT.csv (Dezimalpunkt, Trennzeichen Semikolon).
    /// </summary>
    public static class DataRecorder
    {
        private static readonly object _lock = new object();
        private static readonly Dictionary<int, DateTime> _lastWrite = new Dictionary<int, DateTime>();

        private static readonly string Header =
            "time;group;id;soc;voltage;current;temp;cellTempMax;cellMin;cellMax;deltaMv;soh;cycles;alarm;" +
            string.Join(";", Enumerable.Range(1, 16).Select(i => "c" + i)) + ";cellTempMin;balCells";

        public static string SamplesDir { get { return Path.Combine(Settings.Current.DataDir, "samples"); } }
        public static string SamplePath(DateTime d) { return Path.Combine(SamplesDir, "samples_" + d.ToString("yyyy-MM-dd") + ".csv"); }

        private static string F(double v, string fmt) { return v.ToString(fmt, CultureInfo.InvariantCulture); }

        public static void Record(List<Battery> batteries, bool force = false)
        {
            if (batteries == null || batteries.Count == 0) return;
            DateTime now = DateTime.Now;
            double minSec = Settings.Current.SampleIntervalMinutes * 60 - 15; // 15 s Toleranz

            try
            {
                var sb = new StringBuilder();
                var written = new List<int>();
                lock (_lock)
                {
                    foreach (var b in batteries)
                    {
                        if (b.CellsStale || b.Cells.Count < 4) continue; // nur frische, vollständige Zelldaten
                        DateTime last;
                        if (!force && _lastWrite.TryGetValue(b.Uid, out last) && (now - last).TotalSeconds < minSec) continue;

                        bool alarm = Util.IsAbnormal(b.VoltState) || Util.IsAbnormal(b.CurrState) || Util.IsAbnormal(b.TempState);
                        sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss")).Append(';')
                          .Append(b.Group).Append(';').Append(b.Id).Append(';').Append(b.Soc).Append(';')
                          .Append(F(b.Voltage, "F3")).Append(';').Append(F(b.Current, "F2")).Append(';')
                          .Append(F(b.Temperature, "F1")).Append(';').Append(F(b.CellTempMax, "F1")).Append(';')
                          .Append(F(b.CellMin, "F3")).Append(';').Append(F(b.CellMax, "F3")).Append(';')
                          .Append(F(b.CellDelta, "F0")).Append(';').Append(b.Soh).Append(';').Append(b.Cycles).Append(';')
                          .Append(alarm ? 1 : 0);
                        for (int i = 0; i < 16; i++)
                        {
                            sb.Append(';');
                            double v;
                            if (b.Cells.TryGetValue(i, out v)) sb.Append(F(v, "F3"));
                        }
                        sb.Append(';').Append(F(b.CellTempMin, "F1"));
                        sb.Append(';').Append(Util.FormatBalMask(b.BalancingMask));
                        sb.Append(Environment.NewLine);
                        written.Add(b.Uid);
                    }
                    if (sb.Length == 0) return;

                    Directory.CreateDirectory(SamplesDir);
                    string path = SamplePath(now);
                    if (!File.Exists(path)) File.AppendAllText(path, Header + Environment.NewLine);
                    File.AppendAllText(path, sb.ToString());
                    foreach (int uid in written) _lastWrite[uid] = now;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Aufzeichnung fehlgeschlagen: " + ex.Message);
            }
        }
    }
}
