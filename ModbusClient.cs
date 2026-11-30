using System;
using System.IO;
using System.Net.Sockets;

namespace PylontechDeluxe
{
    public class ModbusException : IOException
    {
        public int Code { get; private set; }
        public ModbusException(int code) : base(Describe(code)) { Code = code; }
        private static string Describe(int code)
        {
            return code == 2 ? "Register existiert nicht (Illegal Data Address)"
                 : code == 10 || code == 11 ? "Unit-ID nicht gefunden bzw. Gerät antwortet nicht"
                 : "Modbus-Fehlercode " + code;
        }
    }

    /// <summary>Eine Modbus-TCP-Verbindung (Funktion 03, Register lesen). Keine Zusatzpakete nötig.</summary>
    public class ModbusSession : IDisposable
    {
        private readonly TcpClient _client = new TcpClient();
        private readonly NetworkStream _stream;
        private ushort _tid = 0;

        public ModbusSession(string host, int port, int timeoutMs = 3000)
        {
            var connect = _client.ConnectAsync(host, port);
            if (!connect.Wait(timeoutMs)) throw new TimeoutException("Keine Verbindung zu " + host + ":" + port);
            _client.ReceiveTimeout = timeoutMs;
            _client.SendTimeout = timeoutMs;
            _stream = _client.GetStream();
        }

        public ushort[] Read(byte unitId, ushort address, ushort count)
        {
            _tid++;
            byte[] req = new byte[]
            {
                (byte)(_tid >> 8), (byte)(_tid & 0xFF),   // Transaction-ID
                0x00, 0x00,                                // Protokoll-ID
                0x00, 0x06,                                // Länge
                unitId,
                0x03,                                      // Funktion: Holding Register lesen
                (byte)(address >> 8), (byte)(address & 0xFF),
                (byte)(count >> 8), (byte)(count & 0xFF)
            };
            _stream.Write(req, 0, req.Length);

            byte[] head = ReadExact(9); // MBAP (7) + Funktion + Byteanzahl/Fehlercode
            if ((head[7] & 0x80) != 0) throw new ModbusException(head[8]);
            int bytes = head[8];
            byte[] data = ReadExact(bytes);
            var result = new ushort[bytes / 2];
            for (int i = 0; i < result.Length; i++) result[i] = (ushort)((data[2 * i] << 8) | data[2 * i + 1]);
            return result;
        }

        private byte[] ReadExact(int n)
        {
            byte[] buf = new byte[n];
            int off = 0;
            while (off < n)
            {
                int r = _stream.Read(buf, off, n - off);
                if (r <= 0) throw new IOException("Verbindung unerwartet beendet");
                off += r;
            }
            return buf;
        }

        public void Dispose() { try { _client.Close(); } catch { } }
    }

    public static class ModbusClient
    {
        public static ushort[] ReadRegisters(string host, int port, byte unitId, ushort address, ushort count, int timeoutMs = 3000)
        {
            using (var m = new ModbusSession(host, port, timeoutMs)) return m.Read(unitId, address, count);
        }
    }

    /// <summary>Liest den SOC vom Cerbo GX, der die Messfenster auslöst (Modbus oder MQTT).</summary>
    public static class SystemSocReader
    {
        public static double? Value;
        public static DateTime Time = DateTime.MinValue;
        public static string Error = "";
        private static DateTime _last = DateTime.MinValue;
        private static string _printed = "";

        // "Ausgefallen" = noch nie gelesen oder seit über 5 Minuten kein Wert
        public static bool Failing { get { return !Value.HasValue || (DateTime.Now - Time).TotalMinutes > 5; } }

        // Zeitpunkt des Programmstarts bzw. der letzten Änderung der Einstellungen
        public static DateTime ResetTime = DateTime.Now;

        public static void Reset() { Value = null; Time = DateTime.MinValue; Error = ""; _last = DateTime.MinValue; _printed = ""; ResetTime = DateTime.Now; }

        public static bool TryRead(out double soc, out string error)
        {
            soc = 0; error = null;
            var c = Settings.Current;

            if (c.SocSource == "Mqtt")
            {
                CerboMqtt.EnsureRunning();
                var d = CerboMqtt.GetData();
                if (d == null || !d.Soc.HasValue) { error = "Noch keine MQTT-Daten vom Cerbo (" + CerboMqtt.Status + ")"; return false; }
                soc = d.Soc.Value;
                if (soc < 0 || soc > 100) { error = "Unplausibler SOC-Wert " + soc.ToString("F1"); return false; }
                return true;
            }

            if (string.IsNullOrWhiteSpace(c.ModbusHost)) { error = "Keine IP-Adresse eingetragen"; return false; }
            try
            {
                var r = ModbusClient.ReadRegisters(c.ModbusHost.Trim(), c.ModbusPort, (byte)c.ModbusUnitId, (ushort)c.ModbusSocRegister, 1);
                if (r.Length < 1) { error = "Leere Antwort"; return false; }
                if (r[0] == 0xFFFF) { error = "Cerbo meldet keinen SOC (ungültiger Wert)"; return false; }
                soc = r[0] / c.ModbusSocDivisor;
                if (soc < 0 || soc > 100) { error = "Unplausibler SOC-Wert " + soc.ToString("F1") + " (Skalierung prüfen)"; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return false;
            }
        }

        public static void UpdateIfDue()
        {
            // Solange noch kein Wert vorliegt (Start, geänderte Einstellungen), schnell nachfragen, danach im eingestellten Takt
            if ((DateTime.Now - _last).TotalSeconds < (Value.HasValue ? Settings.Current.ModbusPollSeconds : 4)) return;
            _last = DateTime.Now;
            double s; string e;
            if (TryRead(out s, out e))
            {
                Value = s; Time = DateTime.Now; Error = "";
                if (_printed != "") { Console.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] Cerbo wieder erreichbar."); _printed = ""; }
            }
            else
            {
                Error = e;
                if (_printed != e)
                {
                    _printed = e;
                    Console.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] Cerbo-Fehler: " + e + " (nach 5 Min. ohne Wert wird per RS232 abgefragt)");
                }
            }
        }
    }
}
