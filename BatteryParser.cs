using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PylontechDeluxe
{
    public class BatteryParser
    {
        public static List<Battery> ParsePwr(string rawData)
        {
            List<Battery> list = new List<Battery>();
            string[] lines = rawData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            Dictionary<string, int> colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                string[] parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length < 5) continue;

                // 1. Header-Zeile robust erkennen: irgendwo "Power" UND "Volt" enthalten
                int powerIdx = Array.IndexOf(parts, "Power");
                if (powerIdx >= 0 && Array.IndexOf(parts, "Volt") > powerIdx)
                {
                    colMap.Clear();
                    for (int i = powerIdx; i < parts.Length; i++)
                    {
                        colMap[parts[i]] = i - powerIdx;
                    }
                    continue;
                }

                // 2. Daten auslesen, sobald die Header-Map existiert und Zeile mit ID beginnt
                if (colMap.Count > 0 && int.TryParse(parts[0], out int id) && id >= 1 && id <= 16)
                {
                    try
                    {
                        string Get(string key) => colMap.ContainsKey(key) && colMap[key] < parts.Length ? parts[colMap[key]] : "0";
                        string GetStr(string key) => colMap.ContainsKey(key) && colMap[key] < parts.Length ? parts[colMap[key]] : "Normal";

                        double volt = double.Parse(Get("Volt")) / 1000.0;
                        string status = GetStr("Base.St");

                        if (volt > 10.0 && status.ToLower() != "absent")
                        {
                            list.Add(new Battery()
                            {
                                Id = id,
                                Voltage = volt,
                                Current = double.Parse(Get("Curr")) / 1000.0,
                                Temperature = double.Parse(Get("Tempr")) / 1000.0,
                                CellTempMin = double.Parse(Get("Tlow")) / 1000.0,
                                CellTempMax = double.Parse(Get("Thigh")) / 1000.0,
                                Soc = int.Parse(Get("Coulomb").Replace("%", "")),
                                Status = status,
                                VoltState = GetStr("Volt.St"),
                                CurrState = GetStr("Curr.St"),
                                TempState = GetStr("Temp.St")
                            });
                        }
                    }
                    catch
                    {
                        // Fehlerhafte Zeilen ignorieren
                    }
                }
            }
            return list;
        }

        public static void ParseBat(string rawData, Battery bat)
        {
            string pattern = @"^(?<cell>\d{1,2})\s+(?<volt>\d{4})";
            string[] lines = rawData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int balMask = 0;

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                Match m = Regex.Match(trimmed, pattern);
                if (m.Success)
                {
                    int cellId = int.Parse(m.Groups["cell"].Value);
                    double cellVolt = double.Parse(m.Groups["volt"].Value) / 1000.0;
                    bat.Cells[cellId] = cellVolt;
                    if (cellVolt < bat.CellMin) bat.CellMin = cellVolt;
                    if (cellVolt > bat.CellMax) bat.CellMax = cellVolt;

                    // BAL-Flag am Zeilenende erkennen (Pylontech liefert 'Y' bei aktivem Balancing, 'N' sonst)
                    bool isBal = false;
                    string[] parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 5)
                    {
                        string last = parts[parts.Length - 1];
                        if (last.Equals("Y", StringComparison.OrdinalIgnoreCase) || last.Equals("Yes", StringComparison.OrdinalIgnoreCase))
                            isBal = true;
                        else if (parts.Length >= 6 && (parts[parts.Length - 2].Equals("Y", StringComparison.OrdinalIgnoreCase) || parts[parts.Length - 2].Equals("Yes", StringComparison.OrdinalIgnoreCase)))
                            isBal = true;
                    }
                    bat.CellBalancing[cellId] = isBal;
                    if (isBal && cellId >= 0 && cellId < 16) balMask |= (1 << cellId);
                }
            }
            bat.BalancingMask = balMask;
            if (bat.Cells.Count > 0) bat.CellDelta = Math.Round((bat.CellMax - bat.CellMin) * 1000, 0);
        }

        public static void ParseInfo(string rawData, Battery bat)
        {
            Match mName = Regex.Match(rawData, @"Device name\s*:\s*(?<val>[A-Za-z0-9_-]+)");
            if (mName.Success) bat.DeviceName = mName.Groups["val"].Value;
            Match mFw = Regex.Match(rawData, @"Main Soft version\s*:\s*(?<val>[A-Za-z0-9.-]+)");
            if (mFw.Success) bat.Firmware = mFw.Groups["val"].Value;
            Match mBar = Regex.Match(rawData, @"Barcode\s*:\s*(?<val>[A-Za-z0-9]+)");
            if (mBar.Success) bat.Barcode = mBar.Groups["val"].Value;
        }

        public static void ParseStat(string rawData, Battery bat)
        {
            Match mCycle = Regex.Match(rawData, @"CYCLE Times\s*:\s*(?<val>\d+)");
            if (mCycle.Success) bat.Cycles = int.Parse(mCycle.Groups["val"].Value);
            Match mSoh = Regex.Match(rawData, @"\bSOH\s*:\s*(?<val>\d+)");
            if (mSoh.Success) bat.Soh = int.Parse(mSoh.Groups["val"].Value);
        }

        public static void ParseLog(string rawData, Battery bat)
        {
            string pattern = @"Time\s*:\s*(?<time>[^\r\n]+)[\s\S]*?Info\s*:\s*(?<info>[^\r\n]+)";
            MatchCollection matches = Regex.Matches(rawData, pattern);
            foreach (Match m in matches)
            {
                bat.Events.Add(new LogEvent
                {
                    Time = m.Groups["time"].Value.Trim(),
                    Info = m.Groups["info"].Value.Trim()
                });
            }
        }
    }
}
