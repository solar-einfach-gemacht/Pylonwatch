using System;
using System.Collections.Generic;

namespace PylontechDeluxe
{
    public class LogEvent
    {
        public string Time { get; set; }
        public string Info { get; set; }
    }

    public class Battery
    {
        // Gruppe = Nummer des Masters / COM-Ports (1..3)
        public int Group { get; set; } = 1;
        // Id = Adresse des Akkus innerhalb der Gruppe (1..16)
        public int Id { get; set; }
        // Eindeutige ID über alle Gruppen hinweg
        public int Uid => Group * 100 + Id;

        public string DeviceName { get; set; } = "Unbekannt";
        public string Firmware { get; set; } = "Unbekannt";
        public string Barcode { get; set; } = "Unbekannt";
        public int Cycles { get; set; } = 0;
        public int Soh { get; set; } = 0;
        public double Voltage { get; set; }
        public double Current { get; set; }
        public int Soc { get; set; }

        public string Status { get; set; } = "";
        public string VoltState { get; set; } = "Normal";
        public string CurrState { get; set; } = "Normal";
        public string TempState { get; set; } = "Normal";

        public double Temperature { get; set; }
        public double CellTempMin { get; set; }
        public double CellTempMax { get; set; }

        public Dictionary<int, double> Cells { get; set; } = new Dictionary<int, double>();
        // Balancing-Status je Zelle (0-basiert, aus der BAL-Spalte von 'bat N')
        public Dictionary<int, bool> CellBalancing { get; set; } = new Dictionary<int, bool>();
        public int BalancingMask { get; set; } = 0;
        public bool IsBalancing { get { return BalancingMask != 0; } }

        public double CellMin { get; set; } = 999.0;
        public double CellMax { get; set; } = 0.0;
        public double CellDelta { get; set; } = 0.0;
        // Zellwerte stammen aus einer früheren Messung (Sparmodus, außerhalb der SOC-Fenster)
        public bool CellsStale { get; set; } = false;
        // Wann wurden die Werte dieses Akkus zuletzt per RS232 gelesen?
        public DateTime ReadTime { get; set; } = DateTime.MinValue;
        public DateTime CellsTime { get; set; } = DateTime.MinValue;

        public List<LogEvent> Events { get; set; } = new List<LogEvent>();
    }
}
