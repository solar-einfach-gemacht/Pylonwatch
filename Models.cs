using System;
using System.Collections.Generic;
using System.Linq;

namespace PylontechDeluxe
{
    public static class Util
    {
        public static bool IsAbnormal(string state)
        {
            return !string.IsNullOrEmpty(state) && !string.Equals(state, "normal", StringComparison.OrdinalIgnoreCase);
        }

        public static double Median(List<double> v)
        {
            if (v == null || v.Count == 0) return 0;
            var s = v.OrderBy(x => x).ToList();
            int n = s.Count;
            return n % 2 == 1 ? s[n / 2] : (s[n / 2 - 1] + s[n / 2]) / 2.0;
        }

        public static string Label(int uid)
        {
            int g = uid / 100, i = uid % 100;
            return i == 0 ? "Gruppe " + g : "G" + g + "-" + i;
        }

        /// <summary>Wandelt eine Balancing-Bitmaske (Bit 0 = Zelle 1) in lesbare Zellnummern um, z. B. "1,4,11".</summary>
        public static string FormatBalMask(int mask)
        {
            if (mask == 0) return "";
            var list = new List<string>();
            for (int i = 0; i < 16; i++)
                if ((mask & (1 << i)) != 0) list.Add((i + 1).ToString());
            return string.Join(",", list);
        }

        /// <summary>Parst "1,4,11" zurück in eine Bitmaske (Bit 0 = Zelle 1).</summary>
        public static int ParseBalMask(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            int mask = 0;
            foreach (var part in text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int n;
                if (int.TryParse(part.Trim(), out n) && n >= 1 && n <= 16)
                    mask |= (1 << (n - 1));
            }
            return mask;
        }

        public static int PopCount(int mask)
        {
            int c = 0;
            for (int i = 0; i < 16; i++) if ((mask & (1 << i)) != 0) c++;
            return c;
        }
    }

    // Ein gespeicherter Messpunkt (eine Zeile der CSV)
    public class Sample
    {
        public DateTime Time;
        public int Group, Id, Soc, Soh, Cycles, Alarm;
        public double Voltage, Current, Temp, CellTempMax, DeltaMv;
        public double[] Cells = new double[16]; // 0 = nicht vorhanden
        public double CellTempMin = double.NaN; // NaN = nicht aufgezeichnet (ältere Dateien)
        public int BalMask = 0;                 // Bit 0 = Zelle 1 ... Bit 15 = Zelle 16
        public bool HasBalInfo = false;         // true = Spalte balCells war in der CSV vorhanden
    }

    // Tageszusammenfassung eines Akkus
    public class BatterySummary
    {
        public string Date { get; set; }
        public int Group { get; set; }
        public int Id { get; set; }
        public int Uid { get { return Group * 100 + Id; } }
        public int Samples { get; set; }

        public double DeltaMedian { get; set; }
        public double DeltaMax { get; set; }
        public int HighSocSamples { get; set; }
        public double DeltaHighSocMedian { get; set; }
        public double DeltaHighSocMax { get; set; }
        public int IdleSamples { get; set; }
        public double DeltaIdleMedian { get; set; }

        // Zelle, die am stärksten vom Mittelwert abweicht (1-basiert), Abweichung in mV (negativ = tiefer)
        public int OutlierCell { get; set; }
        public double OutlierDevMv { get; set; }
        public double OutlierShare { get; set; }

        public double SocMin { get; set; }
        public double SocMax { get; set; }
        public double TempMax { get; set; }
        public double CellTempMax { get; set; }
        public double MaxChargeA { get; set; }
        public double MaxDischargeA { get; set; }
        public int Soh { get; set; }
        public int Cycles { get; set; }
        public int AlarmSamples { get; set; }
        // Höchste Packspannung bei Ladeende (SOC >= Schwelle) an diesem Tag
        public double VoltHighSocMax { get; set; }
        // Niedrigste Zelltemperatur, während geladen wurde (null = keine Daten)
        public double? ColdChargeMin { get; set; }
    }

    public class Finding
    {
        public string Code { get; set; }
        public int Level { get; set; } // 0 = nur Info, 1 = Warnung, 2 = Alarm
        public string Text { get; set; }
    }

    public class HealthResult
    {
        public int Uid { get; set; }
        public int Group { get; set; }
        public int Id { get; set; }
        public int Score { get; set; }
        public string Grade { get; set; }
        public string Trend { get; set; }
        public double RecentDeltaMv { get; set; }
        public double BaselineDeltaMv { get; set; }
        public string Basis { get; set; }
        public int Soh { get; set; }
        public int Cycles { get; set; }
        public int OutlierCell { get; set; }
        public double OutlierDevMv { get; set; }
        public string Advice { get; set; } = "";
        public int DaysSinceHighSoc { get; set; } = -1;
        public int GapBeforeLastHighSoc { get; set; } = -1;
        public List<Finding> Findings { get; set; } = new List<Finding>();
    }

    // Infokarten für das Dashboard (gelten für das ganze System)
    public class InfoCards
    {
        public bool HasChargeEnd { get; set; }
        public double ChargeEndVoltage { get; set; }
        public double CellVoltageEquivalent { get; set; }
        public string ChargeEndDate { get; set; } = "";
        public bool Gentle { get; set; }
        public double RecommendV { get; set; }
        public int DaysSinceHighSoc { get; set; } = -1;
        public int GapBeforeLastHighSoc { get; set; } = -1;
        public int LongPartialDays { get; set; }
    }

    public class AlertItem
    {
        public string Time { get; set; }
        public string Level { get; set; }
        public int Uid { get; set; }
        public string Label { get; set; }
        public string Code { get; set; }
        public string Text { get; set; }
    }
}
