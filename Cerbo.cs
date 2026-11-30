using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PylontechDeluxe
{
    /// <summary>Ein Messpunkt des Gesamtsystems, wie ihn der Cerbo GX meldet.</summary>
    public class CerboData
    {
        public DateTime Time;
        public double? Soc, Voltage, Current, Power, Temperature, MinCell, MaxCell;
        public int? Modules;
        public string Source = "";

        public double? DeltaMv
        {
            get { return MinCell.HasValue && MaxCell.HasValue && MinCell.Value > 0 ? (double?)Math.Round((MaxCell.Value - MinCell.Value) * 1000.0, 1) : null; }
        }

        public string Describe()
        {
            Func<double?, string, string> f = (v, fmt) => v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) : "-";
            return "SOC " + f(Soc, "F1") + " %, " + f(Voltage, "F2") + " V, " + f(Current, "F1") + " A, " + f(Power, "F0") + " W, "
                 + "Zelle min " + f(MinCell, "F3") + " V / max " + f(MaxCell, "F3") + " V (Differenz " + f(DeltaMv, "F0") + " mV), "
                 + "Module online: " + (Modules.HasValue ? Modules.Value.ToString() : "-");
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Modbus: einfache Abfrage, Zellwerte nur in 10-mV-Schritten (Standard des Cerbo)
    // ---------------------------------------------------------------------------------------------
    public static class CerboModbus
    {
        private static double? Opt(ModbusSession m, byte unit, ushort addr, double div, bool signed)
        {
            try
            {
                var r = m.Read(unit, addr, 1);
                if (r.Length < 1) return null;
                ushort raw = r[0];
                if (!signed && raw == 0xFFFF) return null;      // ungültig
                if (signed && raw == 0x7FFF) return null;       // ungültig
                return (signed ? (short)raw : raw) / div;
            }
            catch (ModbusException) { return null; }            // Register gibt es bei diesem Gerät nicht
        }

        public static CerboData Read(out string error)
        {
            error = null;
            var c = Settings.Current;
            if (string.IsNullOrWhiteSpace(c.ModbusHost)) { error = "Keine IP-Adresse eingetragen"; return null; }
            try
            {
                using (var m = new ModbusSession(c.ModbusHost.Trim(), c.ModbusPort, 3000))
                {
                    byte u = (byte)c.ModbusBatteryUnitId;
                    var d = new CerboData { Time = DateTime.Now, Source = "Modbus" };
                    d.Soc = Opt(m, u, 266, 10, false);
                    d.Voltage = Opt(m, u, 259, 100, false);
                    d.Current = Opt(m, u, 261, 10, true);
                    d.Power = Opt(m, u, 258, 1, true);
                    d.Temperature = Opt(m, u, 262, 10, true);
                    d.MinCell = Opt(m, u, 1290, c.ModbusCellDivisor, false);
                    d.MaxCell = Opt(m, u, 1291, c.ModbusCellDivisor, false);
                    double? mod = Opt(m, u, 1303, 1, false);
                    if (mod.HasValue) d.Modules = (int)mod.Value;
                    if (!d.Soc.HasValue && !d.Voltage.HasValue)
                    {
                        error = "Keine Batteriedaten unter Unit-ID " + u + " (Unit-ID des Batterie-Dienstes am Cerbo prüfen)";
                        return null;
                    }
                    return d;
                }
            }
            catch (Exception ex)
            {
                error = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return null;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // MQTT: millivoltgenau. Minimaler MQTT-3.1.1-Client (nur Empfangen mit QoS 0), keine Zusatzpakete.
    // Der Cerbo sendet Werte nur, solange regelmäßig ein "keepalive" an R/<PortalID>/keepalive gesendet wird.
    // ---------------------------------------------------------------------------------------------
    public static class CerboMqtt
    {
        private static readonly object _lock = new object();
        private static CancellationTokenSource _cts;
        private static Task _task;
        private static string _cfgKey = "";
        // Instanz -> Pfad -> (Wert, Zeitpunkt)
        private static readonly Dictionary<string, Dictionary<string, KeyValuePair<double, DateTime>>> _values =
            new Dictionary<string, Dictionary<string, KeyValuePair<double, DateTime>>>();

        public static string Status = "nicht gestartet";

        public static void EnsureRunning()
        {
            var c = Settings.Current;
            if (string.IsNullOrWhiteSpace(c.MqttHost) || string.IsNullOrWhiteSpace(c.MqttPortalId)) { Stop(); Status = "nicht eingerichtet"; return; }
            string key = c.MqttHost.Trim() + "|" + c.MqttPort + "|" + c.MqttPortalId.Trim();
            lock (_lock)
            {
                if (_task != null && !_task.IsCompleted && _cfgKey == key) return;
                Stop();
                _cfgKey = key;
                _cts = new CancellationTokenSource();
                var tok = _cts.Token;
                string host = c.MqttHost.Trim(), portal = c.MqttPortalId.Trim();
                int port = c.MqttPort;
                Status = "verbinde...";
                _task = Task.Run(() => Loop(host, port, portal, tok));
            }
        }

        public static void Stop()
        {
            lock (_lock)
            {
                if (_cts != null) { try { _cts.Cancel(); } catch { } _cts = null; }
                _task = null;
                _cfgKey = "";
                _values.Clear();
            }
        }

        // ---- Verbindungsschleife ----
        private static void Loop(string host, int port, string portal, CancellationToken tok)
        {
            while (!tok.IsCancellationRequested)
            {
                try { RunSession(host, port, portal, tok); }
                catch (Exception ex)
                {
                    if (!tok.IsCancellationRequested)
                        Status = "Fehler: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message);
                }
                for (int i = 0; i < 100 && !tok.IsCancellationRequested; i++) Thread.Sleep(100); // 10 s Pause
            }
        }

        private static void RunSession(string host, int port, string portal, CancellationToken tok)
        {
            using (var client = new TcpClient())
            {
                var cn = client.ConnectAsync(host, port);
                if (!cn.Wait(5000)) throw new TimeoutException("Keine Verbindung zu " + host + ":" + port);
                client.NoDelay = true;
                var stream = client.GetStream();
                var writeLock = new object();
                using (tok.Register(() => { try { client.Close(); } catch { } }))
                {
                    Action<byte[]> send = p => { lock (writeLock) { stream.Write(p, 0, p.Length); } };

                    // CONNECT
                    var b = new List<byte>();
                    Utf(b, "MQTT"); b.Add(4); b.Add(0x02); b.Add(0x00); b.Add(60);
                    Utf(b, "pylonwatch-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    send(Packet(0x10, b));

                    // Antworten lesen
                    bool subscribed = false;
                    Timer keepalive = null;
                    try
                    {
                        while (true)
                        {
                            int header = ReadByte(stream);
                            int len = 0, mult = 1, digit;
                            do { digit = ReadByte(stream); len += (digit & 127) * mult; mult *= 128; } while ((digit & 128) != 0);
                            byte[] body = ReadExact(stream, len);
                            int type = header >> 4;

                            if (type == 2) // CONNACK
                            {
                                if (body.Length < 2 || body[1] != 0) throw new IOException("MQTT-Broker lehnt die Verbindung ab (Code " + (body.Length > 1 ? body[1] : -1) + ")");
                                var s = new List<byte>();
                                s.Add(0); s.Add(1);
                                Utf(s, "N/" + portal + "/battery/#");
                                s.Add(0);
                                send(Packet(0x82, s));
                                subscribed = true;
                                Status = "verbunden, warte auf Daten";
                                // Der Cerbo sendet nur nach einem keepalive. Alle 30 s wiederholen.
                                Action ka = () =>
                                {
                                    try
                                    {
                                        var p = new List<byte>();
                                        Utf(p, "R/" + portal + "/keepalive");
                                        send(Packet(0x30, p));
                                    }
                                    catch { }
                                };
                                ka();
                                keepalive = new Timer(_ => ka(), null, 30000, 30000);
                            }
                            else if (type == 3 && subscribed) // PUBLISH
                            {
                                int qos = (header >> 1) & 3;
                                int tl = (body[0] << 8) | body[1];
                                string topic = Encoding.UTF8.GetString(body, 2, tl);
                                int idx = 2 + tl + (qos > 0 ? 2 : 0);
                                string payload = Encoding.UTF8.GetString(body, idx, body.Length - idx);
                                Handle(topic, payload);
                            }
                        }
                    }
                    finally { if (keepalive != null) keepalive.Dispose(); }
                }
            }
        }

        private static void Handle(string topic, string payload)
        {
            // N/<portal>/battery/<instanz>/<pfad...>
            var p = topic.Split('/');
            if (p.Length < 5 || p[0] != "N" || p[2] != "battery") return;
            double v;
            try
            {
                using (var doc = JsonDocument.Parse(payload))
                {
                    JsonElement e;
                    if (!doc.RootElement.TryGetProperty("value", out e) || e.ValueKind != JsonValueKind.Number) return;
                    v = e.GetDouble();
                }
            }
            catch { return; }
            string inst = p[3];
            string path = string.Join("/", p.Skip(4));
            lock (_lock)
            {
                Dictionary<string, KeyValuePair<double, DateTime>> d;
                if (!_values.TryGetValue(inst, out d)) { d = new Dictionary<string, KeyValuePair<double, DateTime>>(); _values[inst] = d; }
                d[path] = new KeyValuePair<double, DateTime>(v, DateTime.Now);
            }
            Status = "verbunden, Daten empfangen";
        }

        // ---- Auslesen des letzten Stands ----
        public static CerboData GetData()
        {
            lock (_lock)
            {
                string inst = Choose();
                if (inst == null) return null;
                var d = _values[inst];
                DateTime now = DateTime.Now;
                Func<string, double?> get = path =>
                {
                    KeyValuePair<double, DateTime> kv;
                    return d.TryGetValue(path, out kv) && (now - kv.Value).TotalSeconds < 120 ? (double?)kv.Key : null;
                };
                var r = new CerboData { Time = now, Source = "MQTT (Instanz " + inst + ")" };
                r.Soc = get("Soc");
                r.Voltage = get("Dc/0/Voltage");
                r.Current = get("Dc/0/Current");
                r.Power = get("Dc/0/Power");
                r.Temperature = get("Dc/0/Temperature");
                r.MinCell = get("System/MinCellVoltage");
                r.MaxCell = get("System/MaxCellVoltage");
                double? mod = get("System/NrOfModulesOnline");
                if (mod.HasValue) r.Modules = (int)mod.Value;
                if (!r.Soc.HasValue && !r.Voltage.HasValue) return null;
                return r;
            }
        }

        private static string Choose()
        {
            string cfg = (Settings.Current.MqttBatteryInstance ?? "").Trim();
            if (cfg.Length > 0) return _values.ContainsKey(cfg) ? cfg : null;
            // automatisch: Gerät mit Zellspannungen (BMS), sonst eines mit SOC
            string best = null; DateTime bestT = DateTime.MinValue;
            foreach (var kv in _values)
                if (kv.Value.ContainsKey("System/MinCellVoltage") && kv.Value["System/MinCellVoltage"].Value > bestT) { best = kv.Key; bestT = kv.Value["System/MinCellVoltage"].Value; }
            if (best != null) return best;
            foreach (var kv in _values)
                if (kv.Value.ContainsKey("Soc") && kv.Value["Soc"].Value > bestT) { best = kv.Key; bestT = kv.Value["Soc"].Value; }
            return best;
        }

        // ---- Hilfsfunktionen für das Protokoll ----
        private static void Utf(List<byte> b, string s)
        {
            var d = Encoding.UTF8.GetBytes(s);
            b.Add((byte)(d.Length >> 8)); b.Add((byte)(d.Length & 0xFF)); b.AddRange(d);
        }

        private static byte[] Packet(byte header, List<byte> body)
        {
            var p = new List<byte> { header };
            int len = body.Count;
            do { int d = len % 128; len /= 128; if (len > 0) d |= 128; p.Add((byte)d); } while (len > 0);
            p.AddRange(body);
            return p.ToArray();
        }

        private static int ReadByte(Stream s)
        {
            int b = s.ReadByte();
            if (b < 0) throw new IOException("Verbindung beendet");
            return b;
        }

        private static byte[] ReadExact(Stream s, int n)
        {
            byte[] buf = new byte[n];
            int off = 0;
            while (off < n)
            {
                int r = s.Read(buf, off, n - off);
                if (r <= 0) throw new IOException("Verbindung beendet");
                off += r;
            }
            return buf;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Aufzeichnung der Cerbo-Daten (lückenloser Tagesverlauf) in data/cerbo/cerbo_JJJJ-MM-TT.csv
    // ---------------------------------------------------------------------------------------------
    public static class CerboRecorder
    {
        public static string Dir { get { return Path.Combine(Settings.Current.DataDir, "cerbo"); } }
        public static string PathFor(DateTime d) { return Path.Combine(Dir, "cerbo_" + d.ToString("yyyy-MM-dd") + ".csv"); }
        public static string LastStatus = "";
        private const string Header = "time;soc;voltage;current;power;temp;minCell;maxCell;deltaMv;modules";

        public static void Start() { Task.Run(Loop); }

        private static async Task Loop()
        {
            await Task.Delay(8000);
            while (true)
            {
                try { StepOnce(); }
                catch (Exception ex) { LastStatus = "Fehler: " + ex.Message; }
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(10, Settings.Current.CerboRecordSeconds)));
            }
        }

        public static void StepOnce()
        {
            var c = Settings.Current;
            if (c.CerboRecord == "Off") { LastStatus = "aus"; return; }

            CerboData d; string err = null;
            if (c.CerboRecord == "Mqtt")
            {
                CerboMqtt.EnsureRunning();
                d = CerboMqtt.GetData();
                if (d == null) err = "noch keine MQTT-Daten (" + CerboMqtt.Status + ")";
            }
            else d = CerboModbus.Read(out err);

            if (d == null) { LastStatus = "keine Daten: " + err; return; }

            Func<double?, string, string> f = (v, fmt) => v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) : "";
            string row = d.Time.ToString("yyyy-MM-dd HH:mm:ss") + ";" + f(d.Soc, "F1") + ";" + f(d.Voltage, "F2") + ";" + f(d.Current, "F1") + ";" + f(d.Power, "F0") + ";"
                       + f(d.Temperature, "F1") + ";" + f(d.MinCell, "F3") + ";" + f(d.MaxCell, "F3") + ";" + f(d.DeltaMv, "F1") + ";" + (d.Modules.HasValue ? d.Modules.Value.ToString() : "");

            Directory.CreateDirectory(Dir);
            string path = PathFor(d.Time);
            if (!File.Exists(path)) File.AppendAllText(path, Header + Environment.NewLine);
            File.AppendAllText(path, row + Environment.NewLine);
            LastStatus = "ok (" + d.Time.ToString("HH:mm:ss") + ")";
        }
    }
}
