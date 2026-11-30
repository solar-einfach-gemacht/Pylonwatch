using System;
using System.Collections.Generic;

namespace PylontechDeluxe
{
    /// <summary>
    /// Eine Gruppe = ein Master-Akku = ein COM-Port.
    /// Sparmodus: normalerweise nur 'pwr' (1 Befehl). Zellspannungen ('bat N') nur,
    /// wenn der Akku in einem SOC-Fenster liegt und die letzte Messung lange genug her ist.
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
        private bool _masterInfoFetched = false;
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

        /// <param name="fullRead">true = alles lesen (Live-Modus); false = Sparmodus</param>
        public void Poll(bool fullRead)
        {
            if (!IsConnected) return;
            try
            {
                DateTime now = DateTime.Now;
                bool full = fullRead || !_initialDone; // erste Runde nach dem Verbinden immer komplett

                string pwrText = Client.SendCommand("pwr", 1000);
                var batteries = BatteryParser.ParsePwr(pwrText);
                foreach (var b in batteries) { b.Group = Group; b.ReadTime = now; }

                int cellReads = 0;
                foreach (var bat in batteries)
                {
                    var old = Latest.Find(x => x.Id == bat.Id);

                    // --- Zellspannungen: nur im SOC-Fenster (oder im Live-Modus) ---
                    DateTime lastRead;
                    var dec = WindowTracker.Check("b" + bat.Uid, bat.Soc, now);   // pro Akku: normaler Takt, danach langsamer Takt je Fensterdurchgang
                    int needSec = Math.Max(15, dec.IntervalMinutes * 60 - 15);
                    bool due = !_lastCell.TryGetValue(bat.Id, out lastRead) || (now - lastRead).TotalSeconds >= needSec;
                    bool read = full || (due && dec.Allowed);
                    if (read)
                    {
                        string batText = Client.SendCommand($"bat {bat.Id}", 800);
                        BatteryParser.ParseBat(batText, bat);
                        _lastCell[bat.Id] = now;
                        bat.CellsTime = now;
                        cellReads++;
                    }
                    else if (old != null && old.Cells.Count > 0)
                    {
                        bat.Cells = old.Cells;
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
                    if (old != null)
                    {
                        if (bat.Soh == 0) bat.Soh = old.Soh;
                        if (bat.Cycles == 0) bat.Cycles = old.Cycles;
                    }
                }

                if (!_masterInfoFetched && batteries.Count > 0)
                {
                    var master = batteries[0];
                    string infoText = Client.SendCommand($"info {master.Id}", 1200);
                    BatteryParser.ParseInfo(infoText, master);

                    string logText = Client.SendCommand($"log {master.Id}", 2000);
                    BatteryParser.ParseLog(logText, master);

                    if (master.DeviceName != "Unbekannt" || master.Events.Count > 0)
                        _masterInfoFetched = true;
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
                _masterInfoFetched = false;
                if (_failures >= 5)
                {
                    IsConnected = false;
                    Latest = new List<Battery>();
                    try { Client.Disconnect(); } catch { }
                }
            }
        }
    }
}
