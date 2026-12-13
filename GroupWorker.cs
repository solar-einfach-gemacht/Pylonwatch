using System;
using System.Collections.Generic;

namespace PylontechDeluxe
{
    /// <summary>
    /// Eine Gruppe = ein Master-Akku = ein COM-Port.
    /// Sparmodus: normalerweise nur 'pwr' (1 Befehl). Zellspannungen ('bat N') nur,
    /// wenn der Akku in einem SOC-Fenster liegt, der Drift-Fokus-Modus greift oder Live-Abfrage aktiv ist.
    /// </summary>
    public class GroupWorker
    {
        public int Group { get; }
        public string PortName { get; }
        public PylontechClient Client { get; }
        public bool IsConnected { get; private set; }
        public List<Battery> Latest { get; private set; } = new List<Battery>();
        public bool InitialDone { get { return _initialDone; } }

        private readonly Dictionary<int, DateTime> _lastCell = new Dictionary<int, DateTime>();
        private readonly Dictionary<int, DateTime> _statTime = new Dictionary<int, DateTime>();
        private readonly HashSet<int> _infoFetched = new HashSet<int>();
        private bool _masterLogFetched = false;
        private bool _initialDone = false;
        private int _failures = 0;

        public GroupWorker(int group, string portName)
        {
            Group = group;
            PortName = portName;
            Client = new PylontechClient(portName);
        }

        public void Connect()
        {
            Client.Connect();
            IsConnected = true;
        }

        /// <param name="fullRead">true = alles lesen (Live-Modus / Cerbo-Trigger); false = RS232-Sparmodus</param>
        public void Poll(bool fullRead)
        {
            if (!IsConnected) return;
            try
            {
                DateTime now = DateTime.Now;
                var cfg = Settings.Current;
                bool full = fullRead || !_initialDone;

                string pwrText = Client.SendCommand("pwr", 1000);
                var batteries = BatteryParser.ParsePwr(pwrText);
                foreach (var b in batteries) { b.Group = Group; b.ReadTime = now; }

                int cellReads = 0;
                foreach (var bat in batteries)
                {
                    var old = Latest.Find(x => x.Id == bat.Id);

                    // --- Zellspannungen: SOC-Fenster, optionaler Drift-Fokus oder Live-Modus ---
                    DateTime lastRead;
                    bool hasLast = _lastCell.TryGetValue(bat.Id, out lastRead);
                    var dec = WindowTracker.Check("b" + bat.Uid, bat.Soc, now);
                    int needSec = Math.Max(15, dec.IntervalMinutes * 60 - 15);
                    bool due = !hasLast || (now - lastRead).TotalSeconds >= needSec;
                    bool read = full || (due && dec.Allowed);

                    // Optionaler Drift-Fokus im RS232-Betrieb (ohne Cerbo oder wenn Cerbo ausgefallen ist)
                    if (!read && cfg.DriftFocusEnabled && (!Program.ModbusActive || SystemSocReader.Failing))
                    {
                        bool inDriftSoc = bat.Soc >= cfg.DriftFocusMinSoc && bat.Soc <= cfg.DriftFocusMaxSoc;
                        if (DriftFocusTracker.IsBatteryActive(bat.Uid))
                        {
                            int dSec = Math.Max(20, cfg.DriftFocusIntervalSeconds - 5);
                            if (!hasLast || (now - lastRead).TotalSeconds >= dSec) read = true;
                        }
                        else if (inDriftSoc && !DriftFocusTracker.IsBatteryInCooldown(bat.Uid, bat.Soc, now))
                        {
                            int checkSec = Math.Max(60, cfg.SampleIntervalMinutes * 60 - 15);
                            if (!hasLast || (now - lastRead).TotalSeconds >= checkSec) read = true;
                        }
                    }

                    if (read)
                    {
                        string batText = Client.SendCommand($"bat {bat.Id}", 800);
                        BatteryParser.ParseBat(batText, bat);
                        _lastCell[bat.Id] = now;
                        bat.CellsTime = now;
                        cellReads++;

                        if (cfg.DriftFocusEnabled && bat.Cells.Count >= 4 && (!Program.ModbusActive || SystemSocReader.Failing))
                            DriftFocusTracker.CheckBattery(bat.Uid, bat.Soc, bat.CellDelta, now);
                    }
                    else if (old != null && old.Cells.Count > 0)
                    {
                        bat.Cells = old.Cells;
                        bat.CellBalancing = old.CellBalancing;
                        bat.BalancingMask = old.BalancingMask;
                        bat.CellMin = old.CellMin;
                        bat.CellMax = old.CellMax;
                        bat.CellDelta = old.CellDelta;
                        bat.CellsTime = old.CellsTime;
                        bat.CellsStale = true;
                    }

                    // --- SOH / Zyklen: beim Start und danach alle 6 Stunden ---
                    DateTime st;
                    if (!_statTime.TryGetValue(bat.Id, out st) || (now - st).TotalHours >= 6)
                    {
                        string statText = Client.SendCommand($"stat {bat.Id}", 1000);
                        BatteryParser.ParseStat(statText, bat);
                        if (bat.Soh > 0 || bat.Cycles > 0) _statTime[bat.Id] = now;
                    }

                    // --- Modell / Firmware / Seriennummer: einmalig beim Start je Akku ---
                    if (!_infoFetched.Contains(bat.Id))
                    {
                        string infoText = Client.SendCommand($"info {bat.Id}", 900);
                        BatteryParser.ParseInfo(infoText, bat);
                        if (bat.DeviceName != "Unbekannt" || bat.Firmware != "Unbekannt")
                            _infoFetched.Add(bat.Id);
                    }

                    if (old != null)
                    {
                        if (bat.Soh == 0) bat.Soh = old.Soh;
                        if (bat.Cycles == 0) bat.Cycles = old.Cycles;
                        if (bat.DeviceName == "Unbekannt" && old.DeviceName != "Unbekannt") bat.DeviceName = old.DeviceName;
                        if (bat.Firmware == "Unbekannt" && old.Firmware != "Unbekannt") bat.Firmware = old.Firmware;
                        if (bat.Barcode == "Unbekannt" && old.Barcode != "Unbekannt") bat.Barcode = old.Barcode;
                    }
                }

                if (!_masterLogFetched && batteries.Count > 0)
                {
                    var master = batteries[0];
                    string logText = Client.SendCommand($"log {master.Id}", 2000);
                    BatteryParser.ParseLog(logText, master);
                    if (master.Events.Count > 0 || _infoFetched.Contains(master.Id))
                        _masterLogFetched = true;
                }

                if (batteries.Count > 0)
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Gruppe {Group} ({PortName}): {batteries.Count} Akkus, Zellen neu gelesen bei {cellReads}.");

                Latest = batteries;
                if (batteries.Count > 0) _initialDone = true;
                _failures = 0;
            }
            catch (Exception ex)
            {
                _failures++;
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Gruppe {Group} ({PortName}) Warnung: {ex.Message} ({_failures}/5)");
                _masterLogFetched = false;
                if (_failures >= 5)
                {
                    IsConnected = false;
                    Latest = new List<Battery>();
                    _infoFetched.Clear();
                    try { Client.Disconnect(); } catch { }
                }
            }
        }
    }
}
