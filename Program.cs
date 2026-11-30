using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PylontechDeluxe
{
    class Program
    {
        public static readonly List<GroupWorker> Workers = new List<GroupWorker>();
        private static readonly object _workersLock = new object();
        private static readonly string[] _lastErrors = new string[3];
        private static readonly string[] _printedErrors = new string[3];

        public static bool IsConnected
        {
            get { lock (_workersLock) { return Workers.Any(w => w.IsConnected); } }
        }

        public static int PollingIntervalMs { get; set; } = 2000;

        // Vorübergehend alles abfragen (Dashboard-Knopf "Live-Abfrage")
        public static DateTime LiveUntil { get; set; } = DateTime.MinValue;

        public static bool FullRead
        {
            get { return Settings.Current.PollMode != "Smart" || DateTime.Now < LiveUntil; }
        }

        // Knopf "Jetzt auslesen": einmal alles lesen und speichern
        public static volatile bool ReadNowRequested = false;

        // Weckt die Hauptschleife sofort auf (z. B. nach geänderten Einstellungen), ohne einen Komplettabruf auszulösen
        public static volatile bool WakeRequested = false;

        // SOC kommt vom Cerbo (Modbus TCP) statt von den Akkus
        public static bool ModbusActive
        {
            get
            {
                var c = Settings.Current;
                if (c.PollMode != "Smart") return false;
                if (c.SocSource == "Modbus") return !string.IsNullOrWhiteSpace(c.ModbusHost);
                if (c.SocSource == "Mqtt") return !string.IsNullOrWhiteSpace(c.MqttHost) && !string.IsNullOrWhiteSpace(c.MqttPortalId);
                return false;
            }
        }

        private static int CurrentIntervalMs()
        {
            if (FullRead) return PollingIntervalMs;
            // In den ersten 2 Minuten nach dem Start (bzw. nach geänderten Einstellungen) schnell nachfragen, bis der Cerbo den ersten SOC geliefert hat
            if (ModbusActive && SystemSocReader.Time == DateTime.MinValue && (DateTime.Now - SystemSocReader.ResetTime).TotalSeconds < 120) return 5000;
            if (ModbusActive && !SystemSocReader.Failing) return Settings.Current.ModbusPollSeconds * 1000;
            return Settings.Current.LightPollSeconds * 1000;
        }

        /// <summary>Stellt sicher, dass für jeden konfigurierten Port (Settings.Ports) eine Verbindung besteht.</summary>
        public static List<string> ReconnectMissing()
        {
            var errors = new List<string>();
            var ports = Settings.Current.Ports;
            lock (_workersLock)
            {
                for (int i = 0; i < 3; i++)
                {
                    int group = i + 1;
                    string p = (i < ports.Length ? ports[i] : "") ?? "";
                    var w = Workers.Find(x => x.Group == group);

                    if (p.Length == 0)
                    {
                        if (w != null) { try { w.Client.Disconnect(); } catch { } Workers.Remove(w); }
                        _lastErrors[i] = null;
                        continue;
                    }
                    if (w != null && w.IsConnected && w.PortName == p) continue;
                    if (w != null) { try { w.Client.Disconnect(); } catch { } Workers.Remove(w); }

                    try
                    {
                        var nw = new GroupWorker(group, p);
                        nw.Connect();
                        Workers.Add(nw);
                        _lastErrors[i] = null;
                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Gruppe {group}: verbunden mit {p}");
                    }
                    catch (Exception ex)
                    {
                        _lastErrors[i] = ex.Message;
                        errors.Add($"Gruppe {group} ({p}): {ex.Message}");
                        if (_printedErrors[i] != ex.Message)
                        {
                            _printedErrors[i] = ex.Message;
                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Gruppe {group} ({p}) nicht erreichbar: {ex.Message} (neuer Versuch in 60 s)");
                        }
                    }
                }
            }
            return errors;
        }

        /// <summary>Speichert die Zuordnung Gruppe -> Port und verbindet.</summary>
        public static List<string> ApplyPorts(string[] ports)
        {
            var p = new string[3];
            for (int i = 0; i < 3; i++) p[i] = (ports != null && i < ports.Length ? ports[i] : "")?.Trim() ?? "";
            Settings.Current.Ports = p;
            Settings.Current.Save();
            return ReconnectMissing();
        }

        public static object GroupStatus()
        {
            lock (_workersLock)
            {
                return Enumerable.Range(0, 3).Select(i => new
                {
                    Group = i + 1,
                    Port = Settings.Current.Ports[i],
                    Connected = Workers.Any(w => w.Group == i + 1 && w.IsConnected),
                    Error = _lastErrors[i] ?? ""
                }).ToList();
            }
        }

        static void Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            ThreadPool.SetMinThreads(32, 32);   // genug Threads, auch wenn die RS232-Abfragen längere Zeit warten
            Console.WriteLine("Starte PylonWatch " + AppInfo.Version + " ...");
            Console.WriteLine("Daten werden gespeichert in: " + Settings.Current.DataDir);

            WebRenderer.StartServer();
            BackgroundJobs.Start();
            CerboRecorder.Start();
            OpenDashboardApp();

            Console.WriteLine(Settings.Current.PollMode == "Smart"
                ? "Sparmodus: Zellspannungen nur bei SOC " + Settings.Current.SocWindows + " (im Dashboard änderbar)"
                : "Live-Modus: es wird dauerhaft alles abgefragt.");

            if (Settings.Current.AutoConnect && Settings.Current.Ports.Any(p => p.Length > 0))
            {
                Console.WriteLine("Verbinde automatisch mit den gespeicherten Ports...");
                ReconnectMissing();
            }
            else
            {
                Console.WriteLine("Noch keine Ports eingestellt. Bitte im Dashboard verbinden.");
            }
            Console.WriteLine("Beenden mit STRG+C.");

            DateTime lastReconnect = DateTime.Now;
            DateTime lastFullRead = DateTime.MinValue;
            while (true)
            {
                if ((DateTime.Now - lastReconnect).TotalSeconds >= 60)
                {
                    lastReconnect = DateTime.Now;
                    if (Settings.Current.AutoConnect && Settings.Current.Ports.Any(p => p.Length > 0))
                        ReconnectMissing();
                }

                if (ModbusActive) SystemSocReader.UpdateIfDue();

                GroupWorker[] active;
                lock (_workersLock) { active = Workers.Where(w => w.IsConnected).ToArray(); }

                if (active.Length > 0)
                {
                    bool manual = ReadNowRequested;
                    ReadNowRequested = false;
                    bool needInitial = active.Any(w => !w.InitialDone);
                    bool doPoll, full;

                    if (FullRead)
                    {
                        doPoll = true; full = true;                      // Live-Modus / Live-Abfrage
                    }
                    else if (ModbusActive && !SystemSocReader.Failing)
                    {
                        // SOC vom Cerbo: RS232 nur im Messfenster, per Knopf oder für den allerersten Abruf
                        int soc = SystemSocReader.Value.HasValue ? (int)Math.Round(SystemSocReader.Value.Value) : -1;
                        var dec = soc >= 0 ? WindowTracker.Check("system", soc, DateTime.Now) : new WindowDecision { Allowed = false, IntervalMinutes = Settings.Current.SampleIntervalMinutes };
                        bool due = (DateTime.Now - lastFullRead).TotalSeconds >= Math.Max(15, dec.IntervalMinutes * 60 - 15);
                        full = manual || (dec.Allowed && due);
                        doPoll = full || needInitial;
                    }
                    else
                    {
                        doPoll = true; full = manual;                    // Sparmodus über RS232 (oder Modbus ausgefallen)
                    }

                    if (doPoll)
                    {
                        Task.WaitAll(active.Select(w => Task.Factory.StartNew(() => w.Poll(full), TaskCreationOptions.LongRunning)).ToArray());   // eigene Threads: blockieren den Webserver nicht
                        if (full || needInitial) lastFullRead = DateTime.Now;

                        var all = active
                            .SelectMany(w => w.Latest)
                            .OrderBy(b => b.Group).ThenBy(b => b.Id)
                            .ToList();
                        WebRenderer.UpdateData(all);
                        DataRecorder.Record(all, manual);   // Messwerte speichern (Knopf = sofort, ohne Wartezeit)
                        LiveMonitor.Check(all);             // Sofort-Warnungen
                    }
                }

                int waited = 0;
                while (waited < CurrentIntervalMs() && !ReadNowRequested && !WakeRequested)
                {
                    Thread.Sleep(200);
                    waited += 200;
                }
                WakeRequested = false;
            }
        }

        static void OpenDashboardApp()
        {
            // Nur auf Windows mit Bildschirm. Auf dem Raspberry Pi (Linux) wird das Dashboard im Browser geöffnet.
            if (!Platform.IsWindows) return;
            string url = "http://localhost:" + Settings.Current.WebPort + "/";
            try { Process.Start(new ProcessStartInfo { FileName = "msedge", Arguments = $"--app={url}", UseShellExecute = true }); }
            catch
            {
                try { Process.Start(new ProcessStartInfo { FileName = "chrome", Arguments = $"--app={url}", UseShellExecute = true }); }
                catch { try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { } }
            }
        }
    }
}
