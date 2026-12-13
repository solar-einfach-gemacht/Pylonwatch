using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace PylontechDeluxe
{
    public class WebRenderer
    {
        private static HttpListener _listener;
        private static List<Battery> _latestData = new List<Battery>();
        private static readonly object _dataLock = new object();

        public static void UpdateData(List<Battery> batteries)
        {
            lock (_dataLock)
            {
                foreach (var newBat in batteries)
                {
                    var oldBat = _latestData.Find(b => b.Uid == newBat.Uid);
                    if (oldBat != null)
                    {
                        if (newBat.DeviceName == "Unbekannt" && oldBat.DeviceName != "Unbekannt") newBat.DeviceName = oldBat.DeviceName;
                        if (newBat.Firmware == "Unbekannt" && oldBat.Firmware != "Unbekannt") newBat.Firmware = oldBat.Firmware;
                        if (newBat.Barcode == "Unbekannt" && oldBat.Barcode != "Unbekannt") newBat.Barcode = oldBat.Barcode;
                        if (newBat.Soh == 0 && oldBat.Soh > 0) newBat.Soh = oldBat.Soh;
                        if (newBat.Cycles == 0 && oldBat.Cycles > 0) newBat.Cycles = oldBat.Cycles;
                        if (newBat.Events.Count == 0 && oldBat.Events.Count > 0) newBat.Events = oldBat.Events;
                    }
                }
                _latestData = batteries;
            }
        }

        public static void StartServer()
        {
            _listener = new HttpListener();
            try
            {
                _listener.Prefixes.Add("http://+:" + Settings.Current.WebPort + "/");
                _listener.Start();
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine(">>> WLAN-Modus AKTIV! Das Dashboard ist im ganzen Netzwerk erreichbar. <<<");
                Console.ResetColor();
            }
            catch (HttpListenerException)
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add("http://localhost:" + Settings.Current.WebPort + "/");
                _listener.Start();
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine(">>> Lokaler Modus aktiv (Kein WLAN-Zugriff).");
                Console.WriteLine(">>> Tipp: Starte die .exe mit Rechtsklick -> 'Als Administrator ausführen', um das Dashboard fürs gesamte WLAN freizugeben! <<<");
                Console.ResetColor();
            }
            Task.Run(() => ListenAsync());
        }

        private static async Task ListenAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (Exception ex)
                {
                    if (!_listener.IsListening) break;
                    Console.WriteLine("Webserver: " + ex.Message);
                    await Task.Delay(200);
                    continue;
                }
                _ = Task.Run(() => HandleRequest(ctx));
            }
        }

        private static async Task HandleRequest(HttpListenerContext context)
        {
            {
                try
                {
                    var request = context.Request;
                    var response = context.Response;
                    byte[] buffer = new byte[0];
                    response.Headers.Add("Access-Control-Allow-Origin", "*");

                    if (request.Url.AbsolutePath == "/api/ports")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Platform.ListPorts()));
                    }
                    else if (request.Url.AbsolutePath == "/api/status")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                        {
                            connected = Program.IsConnected,
                            version = AppInfo.Version,
                            smart = Settings.Current.PollMode == "Smart",
                            windows = Settings.Current.SocWindows,
                            socSource = Settings.Current.SocSource,
                            systemSoc = Program.ModbusActive ? SystemSocReader.Value : null,
                            modbusError = Program.ModbusActive ? SystemSocReader.Error : "",
                            lightSeconds = Settings.Current.LightPollSeconds,
                            liveUntil = DateTime.Now < Program.LiveUntil ? Program.LiveUntil.ToString("HH:mm") : "",
                            driftEnabled = Settings.Current.DriftFocusEnabled,
                            driftActive = DriftFocusTracker.IsAnyActive,
                            driftStatus = DriftFocusTracker.StatusText
                        }));
                    }
                    else if (request.Url.AbsolutePath == "/api/interval")
                    {
                        response.ContentType = "application/json";
                        if (int.TryParse(request.QueryString["ms"], out int ms))
                        {
                            if (ms >= 2000 && ms <= 300000) Program.PollingIntervalMs = ms;
                        }
                        buffer = Encoding.UTF8.GetBytes("{\"success\":true}");
                    }
                    else if (request.Url.AbsolutePath == "/api/connect")
                    {
                        response.ContentType = "application/json";
                        string portsParam = request.QueryString["ports"] ?? "";
                        var errs = Program.ApplyPorts(portsParam.Split(','));
                        if (Program.IsConnected)
                            buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { success = true, errors = errs }));
                        else
                            buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { success = false, error = errs.Count > 0 ? string.Join(" | ", errs) : "Kein Port ausgewählt." }));
                    }
                    else if (request.Url.AbsolutePath == "/api/settings")
                    {
                        response.ContentType = "application/json";
                        var cfg = Settings.Current;
                        if (request.HttpMethod == "POST")
                        {
                            if (request.Headers["X-Requested-With"] != "pylontech")
                            {
                                response.StatusCode = 403;
                                buffer = Encoding.UTF8.GetBytes("{\"success\":false,\"error\":\"Nicht erlaubt.\"}");
                            }
                            else
                            {
                                string body;
                                using (var sr = new System.IO.StreamReader(request.InputStream, Encoding.UTF8)) body = sr.ReadToEnd();
                                string err = cfg.ApplyFromJson(body);
                                if (err != null) buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { success = false, error = err }));
                                else
                                {
                                    SystemSocReader.Reset();
                                    DriftFocusTracker.Reset();
                                    CerboMqtt.Stop();
                                    Program.WakeRequested = true;
                                    var errs = Program.ReconnectMissing();
                                    buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { success = true, errors = errs }));
                                }
                            }
                        }
                        else
                        {
                            buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                            {
                                cfg.Ports, cfg.AutoConnect, cfg.PollMode, cfg.SocWindows, cfg.LightPollSeconds, cfg.SampleIntervalMinutes,
                                cfg.HighSocThreshold, cfg.DeltaWarnMv, cfg.DeltaAlarmMv, cfg.TempWarnC, cfg.TempAlarmC, cfg.LongPartialChargeDays, cfg.WindowMaxMinutes, cfg.FullMaxMinutes, cfg.SlowSampleMinutes, cfg.TelegramChatId,
                                cfg.DriftFocusEnabled, cfg.DriftFocusMinSoc, cfg.DriftFocusMaxSoc, cfg.DriftFocusDeltaMv, cfg.DriftFocusIntervalSeconds, cfg.DriftFocusMaxMinutes,
                                DriftStatus = DriftFocusTracker.StatusText,
                                cfg.SocSource, cfg.ModbusHost, cfg.ModbusPort, cfg.ModbusUnitId, cfg.ModbusSocRegister, cfg.ModbusSocDivisor, cfg.ModbusPollSeconds,
                                cfg.ModbusBatteryUnitId, cfg.ModbusCellDivisor, cfg.MqttHost, cfg.MqttPort, cfg.MqttPortalId, cfg.MqttBatteryInstance, cfg.CerboRecord, cfg.CerboRecordSeconds, cfg.ChargeEndRecommendV,
                                MqttStatus = CerboMqtt.Status, RecordStatus = CerboRecorder.LastStatus,
                                cfg.MailProvider, cfg.MailHost, cfg.MailPort, cfg.MailSecurity, cfg.MailUser, cfg.MailFrom, cfg.MailTo, cfg.MailSendDaily, cfg.MailSendAlarms, cfg.MailAttachReport, cfg.MailSendMonthly, cfg.MailDailyHour, cfg.MailTrustedCertSha256,
                                MailPassword = string.IsNullOrEmpty(cfg.MailPassword) ? "" : "********", MailStatus = Mail.LastStatus,
                                TelegramBotToken = string.IsNullOrEmpty(cfg.TelegramBotToken) ? "" : "********",
                                DataDir = cfg.DataDir,
                                Groups = Program.GroupStatus()
                            }));
                        }
                    }
                    else if (request.Url.AbsolutePath == "/api/download")
                    {
                        string kind = request.QueryString["kind"] ?? "samples";
                        DateTime dt;
                        if (!DateTime.TryParseExact(request.QueryString["date"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
                        {
                            response.StatusCode = 400;
                            response.ContentType = "text/plain; charset=utf-8";
                            buffer = Encoding.UTF8.GetBytes("Ungültiges Datum.");
                        }
                        else
                        {
                            string file = kind == "report" ? DailyAnalyzer.ReportPath(dt)
                                        : kind == "summary" ? DailyAnalyzer.SummaryPath(dt)
                                        : kind == "drift" ? DriftRecorder.PathFor(dt)
                                        : DataRecorder.SamplePath(dt);
                            if (System.IO.File.Exists(file))
                            {
                                using (var fs = new System.IO.FileStream(file, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                                using (var ms = new System.IO.MemoryStream()) { fs.CopyTo(ms); buffer = ms.ToArray(); }
                                response.ContentType = kind == "report" ? "text/plain; charset=utf-8" : kind == "summary" ? "application/json" : "text/csv";
                                response.AddHeader("Content-Disposition", "attachment; filename=" + System.IO.Path.GetFileName(file));
                            }
                            else
                            {
                                response.StatusCode = 404;
                                response.ContentType = "text/plain; charset=utf-8";
                                buffer = Encoding.UTF8.GetBytes("Für dieses Datum gibt es keine Datei.");
                            }
                        }
                    }
                    else if (request.Url.AbsolutePath == "/api/readnow")
                    {
                        response.ContentType = "application/json";
                        Program.ReadNowRequested = true;
                        buffer = Encoding.UTF8.GetBytes("{\"success\":true}");
                    }
                    else if (request.Url.AbsolutePath == "/api/modbustest")
                    {
                        response.ContentType = "application/json";
                        double socTest; string errTest;
                        bool okTest = SystemSocReader.TryRead(out socTest, out errTest);
                        buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = okTest, soc = socTest, error = errTest ?? "" }));
                    }
                    else if (request.Url.AbsolutePath == "/auswertung")
                    {
                        response.ContentType = "text/html; charset=utf-8";
                        buffer = Encoding.UTF8.GetBytes(AnalysisPage.Html);
                    }
                    else if (request.Url.AbsolutePath == "/api/summaries")
                    {
                        response.ContentType = "application/json";
                        int daysS; if (!int.TryParse(request.QueryString["days"], out daysS)) daysS = 90;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Summaries(daysS));
                    }
                    else if (request.Url.AbsolutePath == "/api/cells")
                    {
                        response.ContentType = "application/json";
                        int uidC; if (!int.TryParse(request.QueryString["uid"], out uidC)) uidC = 0;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Cells(uidC));
                    }
                    else if (request.Url.AbsolutePath == "/api/balancing")
                    {
                        response.ContentType = "application/json";
                        DateTime db;
                        if (!DateTime.TryParseExact(request.QueryString["date"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out db)) db = DateTime.Today;
                        int uidB; if (!int.TryParse(request.QueryString["uid"], out uidB)) uidB = 0;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Balancing(db, uidB));
                    }
                    else if (request.Url.AbsolutePath == "/api/drift")
                    {
                        response.ContentType = "application/json";
                        DateTime dd;
                        if (!DateTime.TryParseExact(request.QueryString["date"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dd)) dd = DateTime.Today;
                        int uidD; if (!int.TryParse(request.QueryString["uid"], out uidD)) uidD = 0;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Drift(dd, uidD));
                    }
                    else if (request.Url.AbsolutePath == "/api/socspread")
                    {
                        response.ContentType = "application/json";
                        int daysP; if (!int.TryParse(request.QueryString["days"], out daysP)) daysP = 14;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.SocSpread(daysP));
                    }
                    else if (request.Url.AbsolutePath == "/api/cerbo")
                    {
                        response.ContentType = "application/json";
                        DateTime dc;
                        if (!DateTime.TryParseExact(request.QueryString["date"], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dc)) dc = DateTime.Today;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Cerbo(dc));
                    }
                    else if (request.Url.AbsolutePath == "/api/reports")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.ReportList());
                    }
                    else if (request.Url.AbsolutePath == "/api/cerbotest")
                    {
                        response.ContentType = "application/json";
                        bool okT;
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.CerboTest(request.QueryString["source"] ?? "modbus", out okT));
                    }
                    else if (request.Url.AbsolutePath == "/api/mailtest")
                    {
                        response.ContentType = "application/json";
                        if (request.HttpMethod != "POST" || request.Headers["X-Requested-With"] != "pylontech")
                        {
                            response.StatusCode = 403;
                            buffer = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Nicht erlaubt.\"}");
                        }
                        else
                        {
                            string errM = !Mail.Configured
                                ? "Bitte zuerst SMTP-Server und Empfänger eintragen und speichern."
                                : Mail.Send("PylonWatch: Test-Mail", "Das ist eine Test-Mail von PylonWatch.\r\n\r\nWenn du diese Nachricht lesen kannst, funktioniert der E-Mail-Versand.\r\nZeit: " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + "\r\n");
                            buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = errM == null, error = errM ?? "", fingerprint = (errM != null && Mail.LastErrorWasCert) ? Mail.LastFailedCertSha256 : "" }));
                        }
                    }
                    else if (request.Url.AbsolutePath == "/api/cerbolive")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.CerboLive());
                    }
                    else if (request.Url.AbsolutePath == "/api/months")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(AnalysisApi.Months());
                    }
                    else if (request.Url.AbsolutePath == "/api/monthreport")
                    {
                        response.ContentType = "text/plain; charset=utf-8";
                        string mo = request.QueryString["month"] ?? "";
                        DateTime dm;
                        buffer = Encoding.UTF8.GetBytes(DateTime.TryParseExact(mo + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dm)
                            ? MonthlyAnalyzer.LiveReport(mo) : "Ungültiger Monat.");
                    }
                    else if (request.Url.AbsolutePath == "/api/mailtrust")
                    {
                        response.ContentType = "application/json";
                        if (request.HttpMethod != "POST" || request.Headers["X-Requested-With"] != "pylontech")
                        {
                            response.StatusCode = 403;
                            buffer = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Nicht erlaubt.\"}");
                        }
                        else
                        {
                            string remove = request.QueryString["remove"];
                            if (remove == "1") { Settings.Current.MailTrustedCertSha256 = ""; Settings.Current.Save(); buffer = Encoding.UTF8.GetBytes("{\"ok\":true}"); }
                            else if (Mail.LastErrorWasCert && !string.IsNullOrEmpty(Mail.LastFailedCertSha256))
                            {
                                Settings.Current.MailTrustedCertSha256 = Mail.LastFailedCertSha256;
                                Settings.Current.Save();
                                buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = true, fingerprint = Mail.LastFailedCertSha256 }));
                            }
                            else buffer = Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Es gibt kein abgelehntes Zertifikat. Bitte zuerst die Test-Mail senden.\"}");
                        }
                    }
                    else if (request.Url.AbsolutePath == "/api/live")
                    {
                        response.ContentType = "application/json";
                        int minutes;
                        if (!int.TryParse(request.QueryString["minutes"], out minutes)) minutes = 10;
                        Program.LiveUntil = minutes <= 0 ? DateTime.MinValue : DateTime.Now.AddMinutes(Math.Min(minutes, 60));
                        buffer = Encoding.UTF8.GetBytes("{\"success\":true}");
                    }
                    else if (request.Url.AbsolutePath == "/api/health")
                    {
                        response.ContentType = "application/json";
                        buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                        {
                            updated = HealthStore.Updated == DateTime.MinValue ? "-" : HealthStore.Updated.ToString("yyyy-MM-dd HH:mm"),
                            results = HealthStore.Latest,
                            info = HealthStore.Info,
                            alerts = AlertCenter.Recent(30)
                        }));
                    }
                    else if (request.Url.AbsolutePath == "/api/history")
                    {
                        response.ContentType = "application/json";
                        int uid, days;
                        if (!int.TryParse(request.QueryString["uid"], out uid)) uid = 0;
                        if (!int.TryParse(request.QueryString["days"], out days)) days = 90;
                        buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(DailyAnalyzer.HistoryForBattery(uid, Math.Min(days, 730))));
                    }
                    else if (request.Url.AbsolutePath == "/api/report")
                    {
                        response.ContentType = "text/plain; charset=utf-8";
                        string d = request.QueryString["date"] ?? "today";
                        string text;
                        try
                        {
                            DateTime dt;
                            if (d == "today") text = BackgroundJobs.LiveReport();
                            else if (d == "latest")
                            {
                                var files = System.IO.Directory.Exists(DailyAnalyzer.ReportDir)
                                    ? System.IO.Directory.GetFiles(DailyAnalyzer.ReportDir, "report_*.txt") : new string[0];
                                Array.Sort(files);
                                text = files.Length > 0 ? System.IO.File.ReadAllText(files[files.Length - 1]) : "Noch kein abgeschlossener Tagesbericht vorhanden.";
                            }
                            else if (DateTime.TryParseExact(d, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt))
                            {
                                string path = DailyAnalyzer.ReportPath(dt);
                                text = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : "Kein Bericht für dieses Datum.";
                            }
                            else text = "Ungültiges Datum.";
                        }
                        catch (Exception ex) { text = "Fehler: " + ex.Message; }
                        buffer = Encoding.UTF8.GetBytes(text);
                    }
                    else if (request.Url.AbsolutePath == "/api/data")
                    {
                        response.ContentType = "application/json";
                        lock (_dataLock) { buffer = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(_latestData)); }
                    }
                    else
                    {
                        response.ContentType = "text/html; charset=utf-8";
                        buffer = Encoding.UTF8.GetBytes(GetHtmlTemplate());
                    }

                    response.ContentLength64 = buffer.Length;
                    await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
                    response.OutputStream.Close();
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Webfehler bei " + (context != null ? context.Request.Url.AbsolutePath : "?") + ": " + ex.GetType().Name + ": " + ex.Message);
                    try
                    {
                        if (context != null)
                        {
                            var eb = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { success = false, ok = false, error = "Interner Fehler: " + ex.Message }));
                            context.Response.StatusCode = 500;
                            context.Response.ContentType = "application/json";
                            context.Response.ContentLength64 = eb.Length;
                            context.Response.OutputStream.Write(eb, 0, eb.Length);
                            context.Response.OutputStream.Close();
                        }
                    }
                    catch { }
                }
            }
        }

        private static string GetHtmlTemplate()
        {
            return @"
<!DOCTYPE html>
<html lang='de'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>PylonWatch Dashboard</title>
    <style>
        :root { --bg: #f4f7f6; --card-bg: #ffffff; --text-main: #2c3e50; --text-muted: #7f8c8d; --primary: #3498db; --success: #2ecc71; --warning: #f1c40f; --danger: #e74c3c; --bal: #8e44ad; --border-radius: 12px; }
        body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background-color: var(--bg); color: var(--text-main); margin: 0; padding: 20px; }
        .container { max-width: 1200px; margin: 0 auto; }

        .header-container { display: flex; justify-content: space-between; align-items: center; margin-bottom: 20px; flex-wrap: wrap; gap: 10px; }
        h1 { margin: 0; font-weight: 800; color: var(--text-main); }

        .interval-select { padding: 8px 12px; border-radius: 8px; border: 1px solid #bdc3c7; font-size: 14px; font-weight: bold; background: white; cursor: pointer; }

        .btn { background: var(--primary); color: white; border: none; padding: 12px 24px; font-size: 16px; border-radius: 8px; cursor: pointer; font-weight: bold; transition: opacity 0.2s; display: block; margin: 0 auto 20px auto; }
        .btn:hover { opacity: 0.9; }

        #setup-screen { max-width: 420px; margin: 50px auto; background: var(--card-bg); padding: 30px; border-radius: var(--border-radius); box-shadow: 0 4px 15px rgba(0,0,0,0.05); text-align: center; }
        select { width: 100%; padding: 12px; margin: 6px 0 14px 0; border-radius: 8px; border: 1px solid #bdc3c7; font-size: 16px; }
        .port-label { display: block; text-align: left; font-size: 13px; font-weight: bold; color: var(--text-muted); }

        .system-summary { background: linear-gradient(135deg, #2c3e50, #3498db); color: white; border-radius: var(--border-radius); padding: 25px; margin-bottom: 30px; box-shadow: 0 4px 15px rgba(0,0,0,0.1); }
        .summary-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 15px; text-align: center; }
        .summary-val { font-size: 34px; font-weight: 800; margin-top: 5px; }
        .summary-label { font-size: 12px; text-transform: uppercase; font-weight: 700; opacity: 0.8; letter-spacing: 1px; }

        .group-title { font-size: 16px; font-weight: 800; color: var(--text-muted); text-transform: uppercase; letter-spacing: 1px; margin: 25px 0 10px 0; }
        .pack-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); gap: 20px; }
        .pack-card { background: var(--card-bg); border-radius: var(--border-radius); padding: 20px; box-shadow: 0 4px 10px rgba(0,0,0,0.05); cursor: pointer; transition: transform 0.2s, box-shadow 0.2s; border: 2px solid transparent; }
        .pack-card:hover { transform: translateY(-5px); box-shadow: 0 8px 20px rgba(0,0,0,0.1); border-color: var(--primary); }
        .pack-title { font-size: 18px; font-weight: 800; color: var(--text-main); margin-bottom: 15px; display: flex; justify-content: space-between; border-bottom: 1px solid #eee; padding-bottom: 10px; align-items: center;}
        .pack-info { display: flex; justify-content: space-between; margin-bottom: 8px; font-size: 14px; }

        .badge { padding: 3px 8px; border-radius: 6px; font-size: 11px; font-weight: bold; color: white; text-transform: uppercase; margin-left: 6px; }
        .badge-normal { background: var(--text-muted); }
        .badge-charge { background: var(--success); }
        .badge-dischg { background: var(--warning); color: #333; }
        .badge-bal { background: var(--bal); }
        .badge-alarm { background: var(--danger); animation: pulse 1.5s infinite; font-size: 12px; display: inline-block; margin-top: 10px; margin-left: 0; width: 100%; text-align: center; box-sizing: border-box; }

        @keyframes pulse { 0% { opacity: 1; } 50% { opacity: 0.5; } 100% { opacity: 1; } }

        .modal-overlay { display: none; position: fixed; top: 0; left: 0; width: 100%; height: 100%; background: rgba(0,0,0,0.5); z-index: 1000; overflow-y: auto; padding: 20px; box-sizing: border-box; }
        .modal-content { background: var(--card-bg); max-width: 900px; margin: 20px auto; border-radius: var(--border-radius); padding: 30px; position: relative; box-shadow: 0 10px 30px rgba(0,0,0,0.2); }
        .close-btn { position: absolute; top: 20px; right: 25px; font-size: 28px; font-weight: bold; cursor: pointer; color: var(--text-muted); line-height: 1; }
        .close-btn:hover { color: var(--danger); }

        .header-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(130px, 1fr)); gap: 15px; margin-bottom: 25px; }
        .stat-card { background: #f8fafc; padding: 15px; border-radius: 10px; border: 1px solid #e2e8f0; text-align: center; }
        .stat-value { font-size: 20px; font-weight: 700; margin-top: 5px; color: var(--primary); }
        .stat-label { font-size: 11px; text-transform: uppercase; font-weight: 700; color: var(--text-muted); }
        .cells-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(84px, 1fr)); gap: 8px; margin-bottom: 20px; }
        .cell { padding: 10px 5px; border-radius: 6px; text-align: center; font-weight: 700; font-size: 13px; color: white; border: 2px solid transparent; }
        .cell-bal { border-color: #6c3483; box-shadow: 0 0 0 2px rgba(142,68,173,0.35); }
        .bal-tag { display: inline-block; margin-top: 3px; padding: 1px 5px; border-radius: 4px; background: var(--bal); color: #fff; font-size: 9px; letter-spacing: 0.4px; }

        .log-section { background: #f1f5f9; padding: 15px; border-radius: 10px; font-size: 14px; margin-top: 20px; }
        .log-item { padding: 6px 0; border-bottom: 1px solid #e2e8f0; }
        .log-time { font-weight: bold; color: var(--primary); margin-right: 10px; }
        .meta-info { display: flex; justify-content: space-between; font-size: 14px; color: var(--text-muted); margin-bottom: 25px; }
        .health-card { background: var(--card-bg); border-radius: var(--border-radius); padding: 20px; margin-bottom: 25px; box-shadow: 0 4px 10px rgba(0,0,0,0.05); }
        .health-head { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 10px; margin-bottom: 12px; }
        .health-upd { font-size: 12px; color: var(--text-muted); }
        .health-link { font-size: 13px; font-weight: bold; color: var(--primary); text-decoration: none; }
        .health-table { width: 100%; border-collapse: collapse; font-size: 14px; }
        .health-table th { text-align: left; font-size: 11px; text-transform: uppercase; color: var(--text-muted); padding: 6px 8px; border-bottom: 2px solid #eee; }
        .health-table td { padding: 8px; border-bottom: 1px solid #f0f0f0; vertical-align: top; }
        .health-table tr.hrow { cursor: pointer; }
        .health-table tr.hrow:hover { background: #f8fafc; }
        .score-pill { display: inline-block; min-width: 38px; text-align: center; color: white; font-weight: 800; border-radius: 6px; padding: 3px 8px; }
        .alert-list { margin-bottom: 12px; }
        .alert-item { font-size: 13px; padding: 6px 10px; border-radius: 6px; margin-bottom: 4px; }
        .alert-alarm { background: #fdecea; border-left: 4px solid var(--danger); }
        .alert-warn { background: #fef9e7; border-left: 4px solid var(--warning); }
        .info-row { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 12px; margin-bottom: 14px; }
        .info-card { background: #f8fafc; border: 1px solid #e2e8f0; border-left: 5px solid var(--primary); border-radius: 10px; padding: 12px 15px; }
        .info-title { font-size: 11px; text-transform: uppercase; font-weight: 700; color: var(--text-muted); }
        .info-big { font-size: 22px; font-weight: 800; margin: 4px 0; }
        .info-text { font-size: 12px; color: var(--text-muted); }
        .health-box { background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 10px; padding: 12px 15px; margin-bottom: 20px; font-size: 14px; }
    </style>
</head>
<body>
    <div class='container'>

        <div id='setup-screen'>
            <h1>⚡ PylonWatch</h1>
            <h2>System verbinden</h2>
            <p style='color:var(--text-muted);'>Wähle pro Gruppe den USB-Anschluss des Masters. Nicht benötigte Gruppen leer lassen.</p>
            <label class='port-label'>Gruppe 1 (Master 1)</label>
            <select id='portSelect1'><option>Suche Ports...</option></select>
            <label class='port-label'>Gruppe 2 (Master 2)</label>
            <select id='portSelect2'><option value=''>— nicht verwenden —</option></select>
            <label class='port-label'>Gruppe 3 (Master 3)</label>
            <select id='portSelect3'><option value=''>— nicht verwenden —</option></select>
            <button class='btn' style='width:100%; margin-bottom:0;' onclick='connectBms()'>Verbinden</button>
            <div id='setup-error' style='color:var(--danger); margin-top:15px; font-weight:bold;'></div>
        </div>

        <div id='dashboard-screen' style='display:none;'>
            <div class='header-container'>
                <h1>⚡ PylonWatch <span id='viewer-badge' style='display:none; font-size:12px; background:var(--success); color:white; padding:3px 8px; border-radius:5px; vertical-align:middle;'>ZUSCHAUER</span></h1>
                <div>
                    <a href='/auswertung' target='_blank' style='display:inline-block; padding:8px 12px; border-radius:8px; border:1px solid #bdc3c7; background:white; font-weight:bold; margin-right:8px; text-decoration:none; color:var(--text-main); font-size:13.33px;'>&#128202; Auswertung</a>
                    <button id='readBtn' onclick='readNow()' style='padding:8px 12px; border-radius:8px; border:1px solid #bdc3c7; background:white; font-weight:bold; cursor:pointer; margin-right:8px;'>&#128269; Jetzt auslesen</button>
                    <button onclick='openSettings()' style='padding:8px 12px; border-radius:8px; border:1px solid #bdc3c7; background:white; font-weight:bold; cursor:pointer; margin-right:8px;'>&#9881;&#65039; Einstellungen</button>
                    <button id='liveBtn' onclick='startLive()' style='padding:8px 12px; border-radius:8px; border:1px solid #bdc3c7; background:white; font-weight:bold; cursor:pointer; margin-right:12px;'>Live-Abfrage (10 Min)</button>
                    <label for='intervalSelect' style='font-size:14px; font-weight:bold; color:var(--text-muted); margin-right:8px;' title='Wie oft diese Seite neue Werte vom Programm abholt. Im Sparmodus liest das Programm die Akkus unabh&auml;ngig davon nur selten.'>Seite aktualisieren:</label>
                    <select id='intervalSelect' class='interval-select' style='width:auto; margin:0;' onchange='changeInterval()'>
                        <option value='2000'>2 Sekunden (Live)</option>
                        <option value='5000'>5 Sekunden</option>
                        <option value='10000'>10 Sekunden</option>
                        <option value='30000'>30 Sekunden</option>
                        <option value='60000'>1 Minute</option>
                        <option value='300000'>5 Minuten</option>
                    </select>
                </div>
            </div>

            <div id='mode-info' style='font-size:13px; color:var(--text-muted); margin-bottom:15px;'></div>
            <div class='system-summary'>
                <div class='summary-grid'>
                    <div><div class='summary-label'>System SOH</div><div class='summary-val' id='sys-soh'>-- %</div></div>
                    <div><div class='summary-label'>System SOC</div><div class='summary-val' id='sys-soc'>-- %</div></div>
                    <div><div class='summary-label'>System Spannung</div><div class='summary-val' id='sys-volt'>-- V</div></div>
                    <div><div class='summary-label'>Gesamtstrom</div><div class='summary-val' id='sys-curr'>-- A</div></div>
                    <div><div class='summary-label'>Aktive Akkus</div><div class='summary-val' id='sys-packs'>--</div></div>
                    <div><div class='summary-label'>System Drift</div><div class='summary-val' id='sys-drift'>-- mV</div></div>
                </div>
            </div>
            <div id='summary-note' style='font-size:12px; color:var(--text-muted); margin:-18px 0 22px 4px;'></div>
            <div id='cerbo-live'></div>
            <div id='health-section'></div>
            <div id='pack-list'></div>
            <div id='app-version' style='text-align:center; font-size:12px; color:var(--text-muted); margin:30px 0 10px 0;'></div>
        </div>
    </div>

    <div class='modal-overlay' id='settings-modal' onclick='closeSettings(event)'>
        <div class='modal-content' style='max-width:640px;' onclick='event.stopPropagation()'>
            <span class='close-btn' onclick='closeSettings(true)'>&times;</span>
            <div id='settings-body'>Lade...</div>
        </div>
    </div>

    <div class='modal-overlay' id='detail-modal' onclick='closeModal(event)'>
        <div class='modal-content' onclick='event.stopPropagation()'>
            <span class='close-btn' onclick='closeModal(true)'>&times;</span>
            <div id='modal-body'>Lade Details...</div>
        </div>
    </div>

    <script>
        let globalBatteries = [];
        let activeModalId = null;
        let fetchIntervalId = null;
        let healthIntervalId = null;
        let healthData = null;
        let historyCache = {};

        async function fetchT(url, ms) {
            const ctl = new AbortController();
            const timer = setTimeout(() => ctl.abort(), ms || 8000);
            try { return await fetch(url, { signal: ctl.signal }); } finally { clearTimeout(timer); }
        }

        async function getJson(url, tries) {
            let lastErr = null;
            for(let i = 0; i < (tries || 3); i++) {
                try {
                    const r = await fetchT(url, 8000);
                    return await r.json();
                } catch(e) {
                    lastErr = e;
                    await new Promise(res => setTimeout(res, 700));
                }
            }
            throw lastErr;
        }

        function errText(e) {
            if(!e) return 'unbekannter Fehler';
            if(e.name === 'AbortError') return 'Zeit&uuml;berschreitung, das Programm hat nicht rechtzeitig geantwortet';
            return (e.message || 'keine Antwort vom Programm') + ' (Verbindung zum Pi pr&uuml;fen, besser die IP-Adresse statt multigroup.local verwenden)';
        }

        window.onload = async function() {
            try {
                const statRes = await fetchT('/api/status');
                const stat = await statRes.json();

                if (stat.connected) {
                    document.getElementById('setup-screen').style.display = 'none';
                    document.getElementById('dashboard-screen').style.display = 'block';
                    document.getElementById('viewer-badge').style.display = 'inline-block';
                    changeInterval();
                    fetchApi('/api/data');
                    return;
                }

                const res = await fetchT('/api/ports');
                const ports = await res.json();
                if(!Array.isArray(ports)) throw new Error(ports.error || 'Portliste konnte nicht gelesen werden');
                ports.sort();
                let saved = [];
                try { const sr = await fetchT('/api/settings'); saved = (await sr.json()).Ports || []; } catch(e) {}
                for (let g = 1; g <= 3; g++) {
                    const select = document.getElementById('portSelect' + g);
                    select.innerHTML = (g === 1) ? '' : `<option value=''>— nicht verwenden —</option>`;
                    ports.forEach((p, idx) => {
                        const selected = saved.some(x => x) ? (saved[g - 1] === p ? ' selected' : '') : (idx === g - 1 ? ' selected' : '');
                        select.innerHTML += `<option value='${p}'${selected}>${p}</option>`;
                    });
                    if (g === 1 && ports.length === 0) select.innerHTML = `<option value=''>Keine Ports gefunden (Adapter anstecken, dann Seite neu laden)</option>`;
                }
            } catch(e) {
                const sel = document.getElementById('portSelect1');
                if(sel) sel.innerHTML = `<option value=''>Fehler: ${e.message || 'keine Antwort vom Programm'}</option>`;
            }
        };

        async function connectBms() {
            const sel = [1, 2, 3].map(g => document.getElementById('portSelect' + g).value || '');
            const used = sel.filter(p => p !== '');
            if (used.length === 0) {
                document.getElementById('setup-error').innerText = 'Bitte mindestens einen Port wählen.';
                return;
            }
            if (new Set(used).size !== used.length) {
                document.getElementById('setup-error').innerText = 'Jeder Port darf nur einmal verwendet werden.';
                return;
            }
            document.getElementById('setup-error').innerText = 'Verbinde... (Initiale Daten werden geladen)';
            try {
                const res = await fetch('/api/connect?ports=' + encodeURIComponent(sel.join(',')));
                const result = await res.json();
                if(result.success) {
                    document.getElementById('setup-screen').style.display = 'none';
                    document.getElementById('dashboard-screen').style.display = 'block';
                    changeInterval();
                    fetchApi('/api/data');
                } else {
                    document.getElementById('setup-error').innerText = result.error;
                }
            } catch(e) { document.getElementById('setup-error').innerText = 'Netzwerkfehler.'; }
        }

        async function changeInterval() {
            const ms = document.getElementById('intervalSelect').value;
            await fetch('/api/interval?ms=' + ms);
            if(fetchIntervalId) clearInterval(fetchIntervalId);
            fetchIntervalId = setInterval(() => fetchApi('/api/data'), parseInt(ms));
            if(!healthIntervalId) { fetchHealth(); loadMode(); fetchCerboLive(); healthIntervalId = setInterval(() => { fetchHealth(); loadMode(); }, 60000); setInterval(fetchCerboLive, 5000); }
        }

        let fetchBusy = false;
        async function fetchApi(url) {
            if(fetchBusy) return;
            fetchBusy = true;
            try {
                const response = await fetchT(url, 12000);
                globalBatteries = await response.json();
                if(globalBatteries && globalBatteries.length > 0) {
                    renderSummary();
                    updateSummaryNote();
                    renderPackList();
                    if(activeModalId !== null) renderModal(activeModalId);
                }
            } catch (e) { console.error(e); }
            finally { fetchBusy = false; }
        }

        const MAIL_PRESETS = {
            gmail:   { name: 'Gmail',                 host: 'smtp.gmail.com',          port: 465, sec: 'Ssl',      hint: 'Meist n&ouml;tig: 2-Schritt-Best&auml;tigung einschalten und im Google-Konto ein App-Passwort erzeugen.' },
            gmx:     { name: 'GMX',                   host: 'mail.gmx.net',            port: 587, sec: 'StartTls', hint: 'In den GMX-Einstellungen muss der Zugriff f&uuml;r externe Programme (POP3/IMAP) erlaubt sein.' },
            webde:   { name: 'web.de',                host: 'smtp.web.de',             port: 587, sec: 'StartTls', hint: 'In den web.de-Einstellungen muss der Zugriff f&uuml;r externe Programme (POP3/IMAP) erlaubt sein.' },
            tonline: { name: 'T-Online',              host: 'securesmtp.t-online.de',  port: 587, sec: 'StartTls', hint: 'T-Online verlangt f&uuml;r externe Programme oft ein eigenes E-Mail-Passwort (im Kundencenter einstellbar).' },
            outlook: { name: 'Outlook / Hotmail',     host: 'smtp-mail.outlook.com',   port: 587, sec: 'StartTls', hint: 'Microsoft schr&auml;nkt die Anmeldung f&uuml;r externe Programme ein. Falls es nicht klappt, ein anderes Postfach verwenden.' },
            icloud:  { name: 'iCloud',                host: 'smtp.mail.me.com',        port: 587, sec: 'StartTls', hint: 'Ein App-spezifisches Passwort aus dem Apple-Konto verwenden.' },
            yahoo:   { name: 'Yahoo',                 host: 'smtp.mail.yahoo.com',     port: 465, sec: 'Ssl',      hint: 'Ein App-Passwort aus den Yahoo-Kontoeinstellungen verwenden.' },
            ionos:   { name: 'IONOS (1&1)',           host: 'smtp.ionos.de',           port: 587, sec: 'StartTls', hint: 'Benutzername ist die vollst&auml;ndige E-Mail-Adresse.' },
            strato:  { name: 'Strato',                host: 'smtp.strato.de',          port: 465, sec: 'Ssl',      hint: 'Benutzername ist die vollst&auml;ndige E-Mail-Adresse.' }
        };
        let mailTestPending = false;
        let mailPin = '';

        function applyMailPreset() {
            const k = document.getElementById('set-mailprov').value, p = MAIL_PRESETS[k];
            document.getElementById('mail-hint').innerHTML = p ? p.hint : '';
            if(!p) return;
            document.getElementById('set-mailhost').value = p.host;
            document.getElementById('set-mailport').value = p.port;
            document.getElementById('set-mailsec').value = p.sec;
        }

        async function mailTest() {
            const el = document.getElementById('mail-test');
            el.style.color = 'var(--text-muted)';
            el.innerText = 'Speichere und sende Test-Mail...';
            mailTestPending = true;
            await saveSettings();
        }

        async function trustMailCert() {
            const el = document.getElementById('mail-test');
            try {
                const r = await fetch('/api/mailtrust', { method: 'POST', headers: { 'X-Requested-With': 'pylontech' } });
                const t = await r.json();
                if(t.ok) { mailPin = t.fingerprint; el.style.color = 'var(--text-muted)'; el.innerText = 'Zertifikat gespeichert. Sende Test-Mail...'; await runMailTest(); }
                else { el.style.color = 'var(--danger)'; el.innerText = t.error || 'Nicht gespeichert.'; }
            } catch(e) { el.style.color = 'var(--danger)'; el.innerText = 'Netzwerkfehler.'; }
        }

        async function removeMailTrust() {
            try { await fetch('/api/mailtrust?remove=1', { method: 'POST', headers: { 'X-Requested-With': 'pylontech' } }); mailPin = ''; const el = document.getElementById('mail-test'); el.style.color = 'var(--text-muted)'; el.innerText = 'Vertrauen f\u00fcr das gespeicherte Zertifikat wurde entfernt.'; } catch(e) {}
        }

        async function runMailTest() {
            const el = document.getElementById('mail-test');
            try {
                const r = await fetch('/api/mailtest', { method: 'POST', headers: { 'X-Requested-With': 'pylontech' } });
                const t = await r.json();
                el.style.color = t.ok ? 'var(--success)' : 'var(--danger)';
                el.innerText = t.ok ? 'Test-Mail wurde gesendet. Bitte im Postfach (auch im Spam-Ordner) nachsehen.' : t.error;
                if(!t.ok && t.fingerprint) {
                    const fp = t.fingerprint.match(/.{1,2}/g).join(':');
                    el.innerHTML += `<div style='margin-top:10px; padding:10px; background:#fef9e7; border-radius:8px; color:var(--text-main);'>
                        <b>Diesem Server-Zertifikat vertrauen?</b><br>Fingerabdruck (SHA-256): <span style='font-family:monospace; font-size:11px; word-break:break-all;'>${fp}</span><br>
                        <span style='font-size:12px;'>Mach das nur, wenn du im eigenen Heimnetz bist und der Server wirklich dein Mailanbieter ist. Das Programm akzeptiert dann genau dieses Zertifikat. Bei einem neuen Zertifikat des Anbieters musst du es erneut best&auml;tigen.</span><br>
                        <button class='health-link' style='margin-top:6px; background:none; border:1px solid var(--primary); border-radius:8px; padding:6px 10px; cursor:pointer;' onclick='trustMailCert()'>Ja, diesem Zertifikat vertrauen</button></div>`;
                }
            } catch(e) { el.style.color = 'var(--danger)'; el.innerText = 'Netzwerkfehler.'; }
        }

        let settingsData = null;

        async function openSettings() {
            document.getElementById('settings-modal').style.display = 'block';
            document.getElementById('settings-body').innerHTML = 'Lade...';
            try {
                settingsData = await getJson('/api/settings');
                const ports = await getJson('/api/ports');
                renderSettings(ports);
            } catch(e) { document.getElementById('settings-body').innerHTML = 'Einstellungen konnten nicht geladen werden: ' + errText(e); }
        }

        function closeSettings(e) {
            if(e === true || e.target.id === 'settings-modal') document.getElementById('settings-modal').style.display = 'none';
        }

        function renderSettings(ports) {
            const s = settingsData;
            const portOpts = (cur) => {
                let h = `<option value=''>&mdash; nicht verwenden &mdash;</option>`;
                const all = [...ports];
                if(cur && !all.includes(cur)) all.push(cur);
                all.forEach(p => { h += `<option value='${p}'${p === cur ? ' selected' : ''}>${p}</option>`; });
                return h;
            };
            const inp = (label, id, val, hint, type) => `<div style='margin-bottom:10px;'><label class='port-label'>${label}</label><input id='${id}' type='${type || 'number'}' value='${val}' style='width:100%; padding:10px; border-radius:8px; border:1px solid #bdc3c7; font-size:15px; box-sizing:border-box;'>${hint ? `<div style='font-size:11px; color:var(--text-muted)'>${hint}</div>` : ''}</div>`;

            let html = `<h2 style='margin-top:0;'>&#9881;&#65039; Einstellungen</h2>`;
            html += `<div class='group-title' style='margin-top:5px'>USB-RS232-Verbindung (ein Port pro Master / Gruppe)</div>`;
            [0, 1, 2].forEach(i => {
                const g = s.Groups[i];
                let st = '';
                if(s.Ports[i]) st = g.Connected ? `<span style='color:var(--success)'>&#9679; verbunden</span>` : `<span style='color:var(--danger)'>&#9679; nicht verbunden${g.Error ? ': ' + g.Error : ''}</span>`;
                html += `<label class='port-label'>Gruppe ${i + 1} &nbsp; ${st}</label><select id='set-port-${i}'>${portOpts(s.Ports[i])}</select>`;
            });
            html += `<label style='font-size:14px; display:block; margin-bottom:6px;'><input type='checkbox' id='set-auto' ${s.AutoConnect ? 'checked' : ''}> Beim Start automatisch verbinden und bei Verbindungsverlust neu versuchen</label>`;
            html += `<div style='font-size:11px; color:var(--text-muted); margin-bottom:10px;'>Tipp Raspberry Pi: Eintr&auml;ge unter <i>/dev/serial/by-id/&hellip;</i> w&auml;hlen &ndash; sie bleiben auch nach einem Neustart dem jeweiligen Adapter zugeordnet.</div>`;

            html += `<div class='group-title'>Abfrage</div>`;
            html += `<label class='port-label'>Betriebsart</label><select id='set-mode'><option value='Smart'${s.PollMode === 'Smart' ? ' selected' : ''}>Sparmodus (Akkus schonen)</option><option value='Live'${s.PollMode === 'Live' ? ' selected' : ''}>Live (dauerhaft alles abfragen)</option></select>`;
            html += inp('SOC-Fenster f&uuml;r Zellmessung (Sparmodus)', 'set-windows', s.SocWindows, 'von-bis, getrennt mit Semikolon. Beispiel: 96-100;57-60;30-35', 'text');
            html += inp('Pr&uuml;fintervall in Sekunden (nur SOC lesen)', 'set-light', s.LightPollSeconds, '30 bis 3600');
            html += inp('Messintervall in Minuten (Zellen lesen und speichern)', 'set-sample', s.SampleIntervalMinutes, '1 bis 60');
            html += inp('Bei SOC 100 % auf langsamen Takt umschalten nach (Minuten)', 'set-fullmax', s.FullMaxMinutes, 'Ladeende: Steht ein Akku so lange auf 100 %, wird nur noch im langsamen Takt gemessen. 0 = nie umschalten.');
            html += inp('Pro Messfenster auf langsamen Takt umschalten nach (Minuten)', 'set-winmax', s.WindowMaxMinutes, 'So lange wird in einem Fenster im normalen Takt gemessen, dann langsamer. 0 = nie umschalten (dauerhaft normaler Takt, solange der SOC im Fenster liegt).');
            html += inp('Langsamer Takt in Minuten (0 = gar nicht mehr messen)', 'set-slowmin', s.SlowSampleMinutes, 'So bleibt das Balancing nachvollziehbar, ohne die RS232-Leitung zu belasten. Der Takt gilt, bis der SOC das Fenster verl&auml;sst oder ein neuer Tag beginnt.');

            html += `<div class='group-title'>Drift-Fokus-Modus (Zelldrift-Studie, optional)</div>`;
            html += `<div style='font-size:12px; color:var(--text-muted); margin-bottom:8px;'>Zeichnet im mittleren SOC-Bereich (z. B. 10&ndash;90 %) automatisch h&ouml;her aufgel&ouml;st in eine eigene CSV-Datei auf (data/drift/), sobald die Zelldifferenz dauerhaft &uuml;ber der Schwelle liegt. Schont das BMS durch 2-fach-Best&auml;tigung, Hysterese (10 Min) und Zeit-Deckel. Mit aktivem Cerbo GX entsteht vor der Ausl&ouml;sung keinerlei RS232-Last.</div>`;
            html += `<label style='font-size:14px; display:block; margin-bottom:8px;'><input type='checkbox' id='set-driftenabled' ${s.DriftFocusEnabled ? 'checked' : ''}> Drift-Fokus-Modus einschalten</label>`;
            html += `<div style='display:grid; grid-template-columns:1fr 1fr; gap:10px;'>`;
            html += inp('SOC von (%)', 'set-driftminsoc', s.DriftFocusMinSoc, 'Standard: 10');
            html += inp('SOC bis (%)', 'set-driftmaxsoc', s.DriftFocusMaxSoc, 'Standard: 90');
            html += inp('Ausl&ouml;seschwelle (&Delta;U in mV)', 'set-driftdelta', s.DriftFocusDeltaMv, 'Standard: 10 mV');
            html += inp('Aufzeichnungs-Takt (Sekunden)', 'set-driftint', s.DriftFocusIntervalSeconds, '30 bis 600, Standard: 60 s');
            html += `</div>`;
            html += inp('Max. Dauer je Durchgang / BMS-Deckel (Minuten)', 'set-driftmaxmin', s.DriftFocusMaxMinutes, '10 bis 480, Standard: 120 Min');
            if(s.DriftStatus) html += `<div style='font-size:12px; color:var(--text-muted); margin:-4px 0 10px 0;'>Status: ${s.DriftStatus}</div>`;

            html += `<div class='group-title'>Cerbo GX (optional)</div>`;
            html += `<label class='port-label'>Woher kommt der SOC, der die Messfenster ausl&ouml;st? (Sparmodus)</label><select id='set-socsrc'>
                <option value='Rs232'${s.SocSource === 'Rs232' ? ' selected' : ''}>Von den Akkus per RS232 (pwr alle paar Minuten)</option>
                <option value='Mqtt'${s.SocSource === 'Mqtt' ? ' selected' : ''}>Vom Cerbo per MQTT (empfohlen, wenn MQTT am Cerbo l&auml;uft)</option>
                <option value='Modbus'${s.SocSource === 'Modbus' ? ' selected' : ''}>Vom Cerbo per Modbus TCP</option></select>`;
            html += `<label class='port-label'>Zus&auml;tzlich Cerbo-Daten aufzeichnen (l&uuml;ckenloser Tagesverlauf)</label><select id='set-cerborec'>
                <option value='Off'${s.CerboRecord === 'Off' ? ' selected' : ''}>Nein, nur RS232-Messungen in den SOC-Fenstern</option>
                <option value='Mqtt'${s.CerboRecord === 'Mqtt' ? ' selected' : ''}>Ja, per MQTT (millivoltgenau)</option>
                <option value='Modbus'${s.CerboRecord === 'Modbus' ? ' selected' : ''}>Ja, per Modbus (Zellwerte nur in 10-mV-Schritten)</option></select>`;
            html += inp('Cerbo-Daten alle ... Sekunden speichern', 'set-cerbosec', s.CerboRecordSeconds, '10 bis 3600. Ohne Belastung der Akkus, der Cerbo hat die Werte schon.');
            if(s.RecordStatus) html += `<div style='font-size:12px; color:var(--text-muted); margin:-4px 0 10px 0;'>Aufzeichnung: ${s.RecordStatus}</div>`;

            html += `<div style='font-weight:700; margin:12px 0 6px 0;'>MQTT</div>`;
            html += inp('Cerbo IP-Adresse (MQTT)', 'set-mqtthost', s.MqttHost, 'Am Cerbo: Einstellungen &rarr; Dienste &rarr; MQTT einschalten', 'text');
            html += `<div style='display:grid; grid-template-columns:1fr 1fr; gap:10px;'>`;
            html += inp('MQTT-Port', 'set-mqttport', s.MqttPort, 'Standard 1883');
            html += inp('Portal-ID', 'set-mqttportal', s.MqttPortalId, 'Einstellungen &rarr; VRM-Onlineportal', 'text');
            html += `</div>`;
            html += inp('Batterie-Instanz (leer = automatisch)', 'set-mqttinst', s.MqttBatteryInstance, 'Nur n&ouml;tig, wenn mehrere Batteriemonitore am Cerbo h&auml;ngen.', 'text');
            html += `<button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='testCerbo(\'mqtt\')'>MQTT testen</button>`;
            if(s.MqttStatus) html += ` <span style='font-size:12px; color:var(--text-muted)'>Status: ${s.MqttStatus}</span>`;

            html += `<div style='font-weight:700; margin:16px 0 6px 0;'>Modbus TCP</div>`;
            html += inp('Cerbo IP-Adresse (Modbus)', 'set-mbhost', s.ModbusHost, 'Am Cerbo: Einstellungen &rarr; Dienste &rarr; Modbus/TCP einschalten', 'text');
            html += `<div style='display:grid; grid-template-columns:1fr 1fr; gap:10px;'>`;
            html += inp('Modbus-Port', 'set-mbport', s.ModbusPort);
            html += inp('Unit-ID Batterie', 'set-mbbat', s.ModbusBatteryUnitId, 'Dienste &rarr; Modbus/TCP &rarr; Verf&uuml;gbare Dienste');
            html += inp('Unit-ID System (SOC)', 'set-mbunit', s.ModbusUnitId, '100 = Gesamtsystem');
            html += inp('SOC-Register', 'set-mbreg', s.ModbusSocRegister, '843 = System-SOC in %');
            html += inp('SOC-Teiler', 'set-mbdiv', s.ModbusSocDivisor, '1 bei Register 843, 10 bei Batterie-Register 266');
            html += inp('Zellwert-Teiler', 'set-mbcell', s.ModbusCellDivisor, '100 = 10-mV-Schritte (Standard)');
            html += `</div>`;
            html += inp('Cerbo alle ... Sekunden nach dem SOC fragen', 'set-mbpoll', s.ModbusPollSeconds, '5 bis 600');
            html += `<button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='testCerbo(\'modbus\')'>Modbus testen</button>
                     <div id='cerbo-test' style='font-size:13px; margin-top:8px;'></div>`;

            html += `<div class='group-title'>Bewertung und Warnungen</div>`;
            html += inp('Ladeende ab SOC (%)', 'set-highsoc', s.HighSocThreshold, 'Messungen ab diesem SOC z&auml;hlen als Ladeende');
            html += inp('Zelldifferenz Warnung (mV)', 'set-warn', s.DeltaWarnMv, 'Bis ca. 30 mV am Ladeende gilt als normal (Balancing).');
            html += inp('Zelldifferenz Alarm (mV)', 'set-alarm', s.DeltaAlarmMv);
            html += inp('Temperatur Warnung (&deg;C)', 'set-temp', s.TempWarnC, 'Hinweis ab 40 &deg;C ist fest eingestellt.');
            html += inp('Temperatur Alarm (&deg;C)', 'set-tempalarm', s.TempAlarmC, 'Ab 50 &deg;C schaltet der Akku laut Handbuch ab.');
            html += inp('Lange Teilladung ab (Tage ohne Ladeende)', 'set-longpartial', s.LongPartialChargeDays, 'Danach wird ein Hinweis angezeigt (kein Punktabzug).');

            mailPin = s.MailTrustedCertSha256 || '';
            html += `<div class='group-title'>E-Mail-Benachrichtigung (optional)</div>`;
            html += `<div style='font-size:12px; color:var(--text-muted); margin-bottom:8px;'>Funktioniert mit jedem E-Mail-Anbieter. Du bekommst den Tagesbericht und Alarme per Mail. Leer lassen = aus.</div>`;
            html += `<label class='port-label'>E-Mail-Anbieter (f&uuml;llt Server und Port aus)</label><select id='set-mailprov' onchange='applyMailPreset()'>
                <option value=''${!s.MailProvider ? ' selected' : ''}>Anderer Anbieter / manuell eintragen</option>
                ${Object.keys(MAIL_PRESETS).map(k => `<option value='${k}'${s.MailProvider === k ? ' selected' : ''}>${MAIL_PRESETS[k].name}</option>`).join('')}
                </select><div id='mail-hint' style='font-size:12px; color:var(--text-muted); margin:-8px 0 10px 0;'>${s.MailProvider && MAIL_PRESETS[s.MailProvider] ? MAIL_PRESETS[s.MailProvider].hint : ''}</div>`;
            html += inp('SMTP-Server (Postausgangsserver)', 'set-mailhost', s.MailHost, 'Steht in der Hilfe deines Anbieters unter SMTP oder Postausgang.', 'text');
            html += `<div style='display:grid; grid-template-columns:1fr 1fr; gap:10px;'>`;
            html += inp('Port', 'set-mailport', s.MailPort, '465 = SSL/TLS, 587 = STARTTLS');
            html += `<div><label class='port-label'>Verschl&uuml;sselung</label><select id='set-mailsec'><option value='StartTls'${s.MailSecurity !== 'Ssl' ? ' selected' : ''}>STARTTLS (Port 587)</option><option value='Ssl'${s.MailSecurity === 'Ssl' ? ' selected' : ''}>SSL/TLS (Port 465)</option></select></div>`;
            html += `</div>`;
            html += inp('Benutzername (meist die E-Mail-Adresse)', 'set-mailuser', s.MailUser, '', 'text');
            html += inp('Passwort', 'set-mailpass', s.MailPassword, 'Bei Gmail, iCloud und Yahoo ein App-Passwort verwenden, nicht das normale Passwort. ******** = unver&auml;ndert.', 'password');
            html += inp('Absender (leer = Benutzername)', 'set-mailfrom', s.MailFrom, 'Manche Anbieter erlauben nur die eigene Adresse.', 'text');
            html += inp('Empf&auml;nger (mehrere mit Komma trennen)', 'set-mailto', s.MailTo, '', 'text');
            html += `<label style='font-size:14px; display:block; margin-bottom:5px;'><input type='checkbox' id='set-maildaily' ${s.MailSendDaily ? 'checked' : ''}> Tagesbericht per Mail senden</label>`;
            html += `<label style='font-size:14px; display:block; margin-bottom:5px;'><input type='checkbox' id='set-mailalarm' ${s.MailSendAlarms ? 'checked' : ''}> Alarme sofort per Mail senden (mehrere werden geb&uuml;ndelt)</label>`;
            html += `<label style='font-size:14px; display:block; margin-bottom:5px;'><input type='checkbox' id='set-mailmonth' ${s.MailSendMonthly ? 'checked' : ''}> Monatsbericht am 1. des Monats per Mail senden</label>`;
            html += `<label style='font-size:14px; display:block; margin-bottom:10px;'><input type='checkbox' id='set-mailattach' ${s.MailAttachReport ? 'checked' : ''}> Tagesbericht zus&auml;tzlich als Textdatei anh&auml;ngen</label>`;
            html += inp('Tagesbericht senden ab ... Uhr', 'set-mailhour', s.MailDailyHour, '0 bis 23. Der Bericht f&uuml;r den Vortag kommt einmal t&auml;glich ab dieser Uhrzeit.');
            html += `<button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='mailTest()'>Speichern und Test-Mail senden</button>
                     <div id='mail-test' style='font-size:13px; margin-top:8px;'></div>`;
            if(s.MailStatus) html += `<div style='font-size:12px; color:var(--text-muted); margin-top:4px;'>E-Mail: ${s.MailStatus}</div>`;
            if(mailPin) html += `<div style='font-size:12px; color:var(--text-muted); margin-top:4px;'>Vertrautes Server-Zertifikat gespeichert (${mailPin.substring(0, 8)}...). <a href='#' onclick='removeMailTrust(); return false;' style='color:var(--primary)'>Vertrauen entfernen</a></div>`;

            html += `<div class='group-title'>Telegram (optional)</div>`;
            html += inp('Bot-Token', 'set-tgtoken', s.TelegramBotToken, 'Leer lassen = aus. ******** = unver&auml;ndert.', 'password');
            html += inp('Chat-ID', 'set-tgchat', s.TelegramChatId, '', 'text');

            const today = new Date().toISOString().substring(0, 10);
            html += `<div class='group-title'>Daten herunterladen</div>
                <div style='display:flex; gap:8px; align-items:center; flex-wrap:wrap; margin-bottom:6px;'>
                    <input type='date' id='dl-date' value='${today}' style='padding:8px; border-radius:8px; border:1px solid #bdc3c7;'>
                    <button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='dl(\'samples\')'>Rohdaten (CSV)</button>
                    <button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='dl(\'drift\')'>Drift-Studie (CSV)</button>
                    <button class='health-link' style='background:none; border:1px solid var(--primary); border-radius:8px; padding:7px 10px; cursor:pointer;' onclick='dl(\'report\')'>Tagesbericht</button>
                </div>
                <div style='font-size:11px; color:var(--text-muted)'>Speicherort auf dem Ger&auml;t: ${s.DataDir}</div>`;

            html += `<button class='btn' style='width:100%; margin:20px 0 0 0;' onclick='saveSettings()'>Speichern</button>
                     <div id='settings-msg' style='margin-top:12px; font-weight:bold; font-size:14px;'></div>`;
            document.getElementById('settings-body').innerHTML = html;
        }

        async function testCerbo(src) {
            const el = document.getElementById('cerbo-test');
            el.style.color = 'var(--text-muted)';
            el.innerText = 'Teste... (gespeicherte Einstellungen werden verwendet, bitte vorher speichern)';
            try {
                const t = await (await fetch('/api/cerbotest?source=' + src)).json();
                el.style.color = t.ok ? 'var(--success)' : 'var(--danger)';
                el.innerText = t.ok ? t.text : t.error;
            } catch(e) { el.innerText = 'Netzwerkfehler.'; }
        }

        function dl(kind) {
            const d = document.getElementById('dl-date').value;
            window.location = '/api/download?kind=' + kind + '&date=' + d;
        }

        async function saveSettings() {
            const v = id => document.getElementById(id).value;
            const msg = document.getElementById('settings-msg');
            const body = {
                Ports: [0, 1, 2].map(i => v('set-port-' + i)),
                AutoConnect: document.getElementById('set-auto').checked,
                PollMode: v('set-mode'),
                SocWindows: v('set-windows'),
                LightPollSeconds: parseInt(v('set-light')),
                SampleIntervalMinutes: parseInt(v('set-sample')),
                FullMaxMinutes: parseInt(v('set-fullmax')),
                SlowSampleMinutes: parseInt(v('set-slowmin')),
                WindowMaxMinutes: parseInt(v('set-winmax')),
                DriftFocusEnabled: document.getElementById('set-driftenabled').checked,
                DriftFocusMinSoc: parseInt(v('set-driftminsoc')),
                DriftFocusMaxSoc: parseInt(v('set-driftmaxsoc')),
                DriftFocusDeltaMv: parseFloat(v('set-driftdelta')),
                DriftFocusIntervalSeconds: parseInt(v('set-driftint')),
                DriftFocusMaxMinutes: parseInt(v('set-driftmaxmin')),
                SocSource: v('set-socsrc'),
                CerboRecord: v('set-cerborec'),
                CerboRecordSeconds: parseInt(v('set-cerbosec')),
                MqttHost: v('set-mqtthost'),
                MqttPort: parseInt(v('set-mqttport')),
                MqttPortalId: v('set-mqttportal'),
                MqttBatteryInstance: v('set-mqttinst'),
                ModbusHost: v('set-mbhost'),
                ModbusPort: parseInt(v('set-mbport')),
                ModbusBatteryUnitId: parseInt(v('set-mbbat')),
                ModbusUnitId: parseInt(v('set-mbunit')),
                ModbusSocRegister: parseInt(v('set-mbreg')),
                ModbusSocDivisor: parseFloat(v('set-mbdiv')),
                ModbusCellDivisor: parseInt(v('set-mbcell')),
                ModbusPollSeconds: parseInt(v('set-mbpoll')),
                HighSocThreshold: parseInt(v('set-highsoc')),
                DeltaWarnMv: parseFloat(v('set-warn')),
                DeltaAlarmMv: parseFloat(v('set-alarm')),
                TempWarnC: parseFloat(v('set-temp')),
                TempAlarmC: parseFloat(v('set-tempalarm')),
                LongPartialChargeDays: parseInt(v('set-longpartial')),
                MailProvider: v('set-mailprov'),
                MailHost: v('set-mailhost'),
                MailPort: parseInt(v('set-mailport')),
                MailSecurity: v('set-mailsec'),
                MailUser: v('set-mailuser'),
                MailPassword: v('set-mailpass'),
                MailFrom: v('set-mailfrom'),
                MailTo: v('set-mailto'),
                MailSendDaily: document.getElementById('set-maildaily').checked,
                MailSendAlarms: document.getElementById('set-mailalarm').checked,
                MailSendMonthly: document.getElementById('set-mailmonth').checked,
                MailAttachReport: document.getElementById('set-mailattach').checked,
                MailDailyHour: parseInt(v('set-mailhour')),
                MailTrustedCertSha256: mailPin,
                TelegramBotToken: v('set-tgtoken'),
                TelegramChatId: v('set-tgchat')
            };
            msg.style.color = 'var(--text-muted)';
            msg.innerText = 'Speichere und verbinde...';
            try {
                const r = await fetch('/api/settings', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'pylontech' }, body: JSON.stringify(body) });
                const res = await r.json();
                if(res.success) {
                    const warn = (res.errors && res.errors.length > 0);
                    msg.style.color = warn ? 'var(--warning)' : 'var(--success)';
                    msg.innerText = 'Gespeichert.' + (warn ? ' Verbindung fehlgeschlagen: ' + res.errors.join(' | ') : '');
                    const srcs = [];
                    if(body.SocSource === 'Mqtt' || body.CerboRecord === 'Mqtt') srcs.push('mqtt');
                    if(body.SocSource === 'Modbus' || body.CerboRecord === 'Modbus') srcs.push('modbus');
                    for(const src of srcs) {
                        try {
                            msg.innerText += ' Teste ' + (src === 'mqtt' ? 'MQTT' : 'Modbus') + '...';
                            const t = await (await fetch('/api/cerbotest?source=' + src)).json();
                            msg.innerText += t.ok ? ' ' + (src === 'mqtt' ? 'MQTT' : 'Modbus') + ' OK.' : ' ' + (src === 'mqtt' ? 'MQTT' : 'Modbus') + ' fehlgeschlagen: ' + t.error;
                            if(!t.ok) msg.style.color = 'var(--warning)';
                        } catch(e) {}
                    }
                    if(mailTestPending) { mailTestPending = false; await runMailTest(); }
                    loadMode();
                    fetchApi('/api/data');
                } else {
                    mailTestPending = false;
                    const mt = document.getElementById('mail-test');
                    if(mt) { mt.style.color = 'var(--danger)'; mt.innerText = 'Nicht gespeichert: ' + (res.error || ''); }
                    msg.style.color = 'var(--danger)';
                    msg.innerText = res.error || 'Fehler beim Speichern.';
                }
            } catch(e) { msg.style.color = 'var(--danger)'; msg.innerText = 'Netzwerkfehler.'; }
        }

        let cerboLive = null;
        let cerboBusy = false;

        async function fetchCerboLive() {
            if(cerboBusy) return;
            cerboBusy = true;
            try { cerboLive = await getJson('/api/cerbolive', 1); renderCerboLive(); updateSummaryNote(); }
            catch(e) { }
            finally { cerboBusy = false; }
        }

        function renderCerboLive() {
            const el = document.getElementById('cerbo-live');
            if(!el || !cerboLive) return;
            const c = cerboLive;
            if(!c.Configured) { el.innerHTML = ''; return; }
            if(!c.Ok) {
                el.innerHTML = `<div class='health-card' style='padding:12px 18px; color:var(--text-muted); font-size:13px;'>&#9889; Live vom Cerbo: keine Daten. ${c.Error || ''}</div>`;
                return;
            }
            const f = (v, d, u) => (v === null || v === undefined) ? '&ndash;' : v.toFixed(d) + u;
            const cur = c.Current;
            const curTxt = (cur === null || cur === undefined) ? '&ndash;' : (cur > 0.5 ? '+' : '') + cur.toFixed(1) + ' A';
            const curNote = (cur === null || cur === undefined) ? '' : (cur > 0.5 ? 'l&auml;dt' : (cur < -0.5 ? 'entl&auml;dt' : 'Ruhe'));
            const tile = (label, value, note) => `<div class='stat-card'><div class='stat-label'>${label}</div><div class='stat-value'>${value}</div>${note ? `<div style='font-size:11px; color:var(--text-muted);'>${note}</div>` : ''}</div>`;
            let tiles = tile('SOC', f(c.Soc, 1, ' %'), '')
                + tile('Spannung', f(c.Voltage, 2, ' V'), '')
                + tile('Strom', curTxt, curNote)
                + tile('Leistung', f(c.Power, 0, ' W'), '')
                + tile('Niedrigste Zelle', f(c.MinCell, 3, ' V'), 'Gesamtsystem')
                + tile('H&ouml;chste Zelle', f(c.MaxCell, 3, ' V'), 'Gesamtsystem')
                + tile('Zelldifferenz', f(c.DeltaMv, 0, ' mV'), 'System')
                + tile('Module online', (c.Modules === null || c.Modules === undefined) ? '&ndash;' : c.Modules, '');
            el.innerHTML = `<div class='health-card'><div class='health-head'><div class='group-title' style='margin:0'>&#9889; Live vom Cerbo (Gesamtsystem)</div><span class='health-upd'>${c.Source}, Stand ${c.Time}. Belastet die Akkus nicht.</span></div><div class='header-grid' style='margin-bottom:0;'>${tiles}</div></div>`;
        }

        function updateSummaryNote() {
            const el = document.getElementById('summary-note');
            if(!el || !globalBatteries || globalBatteries.length === 0) return;
            let newest = 0;
            globalBatteries.forEach(b => { const t = b.ReadTime ? new Date(b.ReadTime).getTime() : 0; if(t > newest) newest = t; });
            if(newest <= 0) { el.innerHTML = ''; return; }
            const min = Math.round((Date.now() - newest) / 60000);
            const hhmm = new Date(newest).toLocaleTimeString('de-DE', { hour: '2-digit', minute: '2-digit' });
            let t = 'Akkudaten (RS232) zuletzt gelesen: ' + hhmm + ' Uhr';
            if(min >= 3) t += ' (vor ' + min + ' Min.). Im Sparmodus werden die Akkus nur selten gelesen. Aktuelle Werte: Knopf <b>Jetzt auslesen</b>' + (cerboLive && cerboLive.Configured ? ' oder die Cerbo-Karte darunter.' : '.');
            else t += '.';
            el.innerHTML = t;
        }

        async function loadMode() {
            try {
                const r = await fetch('/api/status');
                const s = await r.json();
                const ver = document.getElementById('app-version');
                if(ver && s.version) ver.innerText = 'PylonWatch Version ' + s.version;
                const el = document.getElementById('mode-info');
                if(!el) return;
                if(!s.smart) { el.innerHTML = 'Live-Modus: Das Programm liest die Akkus dauerhaft, im Takt des Feldes &bdquo;Seite aktualisieren&ldquo; oben.'; return; }
                let t;
                if(s.socSource !== 'Rs232') {
                    t = `&#127811; Sparmodus: Der SOC kommt vom Cerbo (${s.systemSoc !== null && s.systemSoc !== undefined ? Math.round(s.systemSoc) + ' %' : 'keine Verbindung'}). Die Akkus werden per RS232 nur bei SOC ${s.windows} oder mit dem Knopf Jetzt auslesen abgefragt. Dazwischen werden die letzten Zellwerte angezeigt.`;
                    if(s.modbusError) t += ` <b style='color:var(--danger)'>Cerbo: ${s.modbusError}</b>`;
                } else {
                    t = `&#127811; Sparmodus: Zellspannungen werden nur bei SOC ${s.windows} gelesen (Pr&uuml;fung alle ${s.lightSeconds} s). Dazwischen werden die letzten Zellwerte angezeigt.`;
                }
                if(s.driftEnabled) {
                    t += ` &middot; <span style='color:${s.driftActive ? 'var(--bal); font-weight:bold' : 'var(--text-muted)'}'>Drift-Fokus: ${s.driftStatus}</span>`;
                }
                if(s.liveUntil) t += ` <b style='color:var(--primary)'>Live-Abfrage aktiv bis ${s.liveUntil} Uhr (Takt: Feld &bdquo;Seite aktualisieren&ldquo;).</b>`;
                else t += ` Das Feld &bdquo;Seite aktualisieren&ldquo; oben bestimmt nur, wie oft diese Seite Werte abholt, nicht wie oft die Akkus gelesen werden.`;
                el.innerHTML = t;
            } catch(e) {}
        }

        async function readNow() {
            const b = document.getElementById('readBtn');
            b.innerText = 'Lese Akkus...';
            b.disabled = true;
            try { await fetch('/api/readnow'); } catch(e) {}
            setTimeout(() => { fetchApi('/api/data'); }, 9000);
            setTimeout(() => { fetchApi('/api/data'); b.innerHTML = '&#128269; Jetzt auslesen'; b.disabled = false; }, 15000);
        }

        async function startLive() {
            try { await fetch('/api/live?minutes=10'); loadMode(); } catch(e) {}
        }

        async function fetchHealth() {
            try {
                const r = await fetch('/api/health');
                healthData = await r.json();
                renderHealth();
                if(activeModalId !== null) renderModal(activeModalId);
            } catch(e) {}
        }

        async function loadHistory(uid) {
            try {
                const r = await fetch('/api/history?uid=' + uid + '&days=90');
                historyCache[uid] = await r.json();
                if(activeModalId === uid) renderModal(uid);
            } catch(e) {}
        }

        function scoreColor(s) {
            if(s >= 85) return 'var(--success)';
            if(s >= 70) return 'var(--warning)';
            if(s >= 50) return '#e67e22';
            return 'var(--danger)';
        }

        function uidLabel(uid) {
            const g = Math.floor(uid / 100), i = uid % 100;
            return i === 0 ? 'Gruppe ' + g : 'G' + g + '-' + i;
        }

        function trendIcon(t) {
            if(t === 'steigend') return '<span style=\'color:var(--danger); font-weight:bold\'>&#8599; steigend</span>';
            if(t === 'fallend') return '<span style=\'color:var(--success)\'>&#8600; fallend</span>';
            if(t === 'stabil') return '&#8594; stabil';
            return '<span style=\'color:var(--text-muted)\'>sammle Daten</span>';
        }

        function renderInfoCards() {
            const i = healthData.info;
            if(!i) return '';
            let cards = '';
            if(i.HasChargeEnd) {
                const col = i.Gentle ? 'var(--success)' : 'var(--primary)';
                cards += `<div class='info-card' style='border-left-color:${col}'>
                    <div class='info-title'>Ladeende-Spannung (${i.ChargeEndDate})</div>
                    <div class='info-big' style='color:${col}'>${i.ChargeEndVoltage.toFixed(2)} V <span style='font-size:13px; font-weight:normal;'>(${i.CellVoltageEquivalent.toFixed(3)} V pro Zelle)</span></div>
                    <div class='info-text'>${i.Gentle ? '<b>Schonend.</b> ' : ''}Praxis-Erfahrung: Ladeende um ${i.RecommendV.toFixed(1)} V schont die Zellen, die Kapazit&auml;t dar&uuml;ber ist minimal. Schon ab 52,4 V k&ouml;nnen nach langer Teilladung einzelne Zellen davonlaufen. Reine Info, kein Einfluss auf den Score.</div></div>`;
            }
            if(i.DaysSinceHighSoc >= 0) {
                const isLong = i.DaysSinceHighSoc >= i.LongPartialDays;
                const col = isLong ? '#e67e22' : 'var(--success)';
                cards += `<div class='info-card' style='border-left-color:${col}'>
                    <div class='info-title'>Letztes Ladeende (SOC &ge; 96 %)</div>
                    <div class='info-big' style='color:${col}'>vor ${i.DaysSinceHighSoc} ${i.DaysSinceHighSoc === 1 ? 'Tag' : 'Tagen'}</div>
                    <div class='info-text'>${i.GapBeforeLastHighSoc >= 0 ? 'Davor ' + i.GapBeforeLastHighSoc + ' Tage ohne Ladeende. ' : ''}${isLong ? 'Lange Teilladung: Eine erh&ouml;hte Zelldifferenz beim n&auml;chsten Ladeende kann vom fehlenden Balancing kommen. Solche Messungen z&auml;hlen vorerst normal im Score.' : 'Regelm&auml;&szlig;ig volle Ladung hilft dem Balancing.'}</div></div>`;
            }
            return cards ? `<div class='info-row'>${cards}</div>` : '';
        }

        function renderHealth() {
            const el = document.getElementById('health-section');
            if(!el || !healthData) return;
            const res = healthData.results || [];
            const alerts = healthData.alerts || [];
            let html = `<div class='health-card'><div class='health-head'>
                <div class='group-title' style='margin:0'>Zustandsbewertung</div>
                <div style='display:flex; gap:14px; align-items:center; flex-wrap:wrap;'>
                    <span class='health-upd'>Stand: ${healthData.updated}</span>
                    <a class='health-link' href='/api/report?date=today' target='_blank'>Tagesbericht heute</a>
                    <a class='health-link' href='/api/report?date=latest' target='_blank'>Letzter Tagesbericht</a>
                </div></div>`;

            html += renderInfoCards();
            if(alerts.length > 0) {
                html += `<div class='alert-list'>`;
                alerts.slice(0, 5).forEach(a => {
                    html += `<div class='alert-item ${a.Level === 'ALARM' ? 'alert-alarm' : 'alert-warn'}'><b>${a.Time}</b> &middot; ${a.Label}: ${a.Text}</div>`;
                });
                html += `</div>`;
            }

            if(res.length === 0) {
                html += `<div style='color:var(--text-muted); padding:10px 0;'>Noch keine Auswertung m&ouml;glich. Es werden zuerst Messwerte gesammelt.</div>`;
            } else {
                html += `<div style='overflow-x:auto;'><table class='health-table'><tr><th>Akku</th><th>Score</th><th>Bewertung</th><th>Zell-Drift</th><th>Trend</th><th>Auff&auml;lligkeiten</th></tr>`;
                res.forEach(r => {
                    let finds = (r.Findings && r.Findings.length > 0) ? r.Findings.map(f => (f.Level >= 2 ? '&#9888;&#65039; ' : (f.Level === 0 ? '&#8505;&#65039; ' : '')) + f.Text).join('<br>') : '<span style=\'color:var(--text-muted)\'>&ndash;</span>';
                    if(r.Advice) finds += `<div style='font-size:12px; margin-top:5px; color:var(--text-main);'><b>Empfehlung:</b> ${r.Advice}</div>`;
                    html += `<tr class='hrow' onclick='openModal(${r.Uid})'>
                        <td><b>${uidLabel(r.Uid)}</b></td>
                        <td><span class='score-pill' style='background:${scoreColor(r.Score)}'>${r.Score}</span></td>
                        <td>${r.Grade}</td>
                        <td>${r.RecentDeltaMv.toFixed(0)} mV <span style='font-size:11px; color:var(--text-muted)'>(${r.Basis})</span></td>
                        <td>${trendIcon(r.Trend)}</td>
                        <td style='font-size:13px'>${finds}</td></tr>`;
                });
                html += `</table></div>`;
            }
            html += `</div>`;
            el.innerHTML = html;
        }

        function renderBatteryHealth(uid) {
            if(!healthData || !healthData.results) return '';
            const r = healthData.results.find(x => x.Uid === uid);
            if(!r) return '';
            let html = `<div class='health-box'><b>Zustand:</b> <span class='score-pill' style='background:${scoreColor(r.Score)}'>${r.Score}</span> ${r.Grade} &nbsp;|&nbsp; Drift (${r.Basis}): ${r.RecentDeltaMv.toFixed(0)} mV &nbsp;|&nbsp; Trend: ${trendIcon(r.Trend)}`;
            if(r.OutlierCell > 0) html += ` &nbsp;|&nbsp; Ausrei&szlig;er-Zelle: ${r.OutlierCell} (${r.OutlierDevMv > 0 ? '+' : ''}${r.OutlierDevMv.toFixed(1)} mV)`;
            if(r.Findings && r.Findings.length > 0) {
                html += `<ul style='margin:8px 0 0 0; padding-left:20px;'>`;
                r.Findings.forEach(f => { html += `<li>${f.Level === 0 ? '&#8505;&#65039; ' : ''}${f.Text}</li>`; });
                html += `</ul>`;
            }
            if(r.Advice) html += `<div style='margin-top:8px;'><b>Empfehlung:</b> ${r.Advice}</div>`;
            return html + `</div>`;
        }

        function renderHistoryChart(uid) {
            const data = historyCache[uid];
            let html = `<div class='stat-label' style='margin-bottom:10px;'>Verlauf der Zelldifferenz (Tageswerte, letzte 90 Tage)</div>`;
            if(!data) return html + `<div style='color:var(--text-muted); margin-bottom:20px;'>Verlauf wird geladen...</div>`;
            if(data.length < 2) return html + `<div style='color:var(--text-muted); margin-bottom:20px;'>Noch zu wenig Daten (mindestens 2 Tage n&ouml;tig).</div>`;

            const series = [
                { key: 'DeltaHighSocMedian', color: '#3498db', name: 'Ladeende (Median)' },
                { key: 'DeltaMedian', color: '#95a5a6', name: 'Alle Daten (Median)' },
                { key: 'DeltaMax', color: '#e74c3c', name: 'Tages-Maximum' }
            ];
            const W = 800, H = 220, pl = 40, pr = 10, pt = 10, pb = 25;
            let maxV = 10;
            data.forEach(d => series.forEach(s => { if(d[s.key] > maxV) maxV = d[s.key]; }));
            maxV = Math.ceil(maxV / 10) * 10;
            const x = i => pl + (data.length === 1 ? 0 : i * (W - pl - pr) / (data.length - 1));
            const y = v => pt + (H - pt - pb) * (1 - v / maxV);

            let svg = `<svg viewBox='0 0 ${W} ${H}' style='width:100%; height:auto; background:#f8fafc; border-radius:10px; border:1px solid #e2e8f0;'>`;
            for(let k = 0; k <= 4; k++) {
                const v = maxV * k / 4;
                svg += `<line x1='${pl}' x2='${W - pr}' y1='${y(v)}' y2='${y(v)}' stroke='#e2e8f0'/><text x='${pl - 5}' y='${y(v) + 4}' font-size='11' text-anchor='end' fill='#7f8c8d'>${Math.round(v)}</text>`;
            }
            series.forEach(s => {
                const pts = data.map((d, i) => d[s.key] > 0 ? x(i) + ',' + y(d[s.key]) : null).filter(p => p);
                if(pts.length > 1) svg += `<polyline fill='none' stroke='${s.color}' stroke-width='2' points='${pts.join(' ')}'/>`;
                else if(pts.length === 1) { const c = pts[0].split(','); svg += `<circle cx='${c[0]}' cy='${c[1]}' r='3' fill='${s.color}'/>`; }
            });
            svg += `<text x='${pl}' y='${H - 6}' font-size='11' fill='#7f8c8d'>${data[0].Date}</text><text x='${W - pr}' y='${H - 6}' font-size='11' text-anchor='end' fill='#7f8c8d'>${data[data.length - 1].Date}</text></svg>`;

            let legend = `<div style='display:flex; gap:16px; font-size:12px; margin:8px 0 20px 0; flex-wrap:wrap;'>`;
            series.forEach(s => { legend += `<span><span style='display:inline-block; width:12px; height:3px; background:${s.color}; margin-right:5px; vertical-align:middle;'></span>${s.name}</span>`; });
            legend += `<span style='color:var(--text-muted)'>(mV)</span></div>`;
            return html + svg + legend;
        }

        function getCellColor(voltage, minVoltage) {
            const diff = (voltage - minVoltage) * 1000;
            if (diff >= 30) return 'var(--danger)';
            if (diff >= 15) return 'var(--warning)';
            return 'var(--success)';
        }

        function getStatusBadge(status) {
            if(!status) return '';
            let st = status.toLowerCase();
            if(st === 'charge') return `<span class='badge badge-charge'>LÄDT</span>`;
            if(st === 'dischg') return `<span class='badge badge-dischg'>ENTLÄDT</span>`;
            if(st === 'idle') return `<span class='badge badge-normal'>STANDBY</span>`;
            return `<span class='badge badge-normal'>${status}</span>`;
        }

        function renderSummary() {
            if(globalBatteries.length === 0) return;
            let sumSoc = 0, sumVolt = 0, sumCurr = 0, sumSoh = 0;
            let validSohCount = 0;
            let globalMinCell = 999.0;
            let globalMaxCell = 0.0;

            globalBatteries.forEach(b => {
                sumSoc += b.Soc;
                sumVolt += b.Voltage;
                sumCurr += b.Current;
                if (b.Soh > 0) { sumSoh += b.Soh; validSohCount++; }
                if (b.CellMin > 0 && b.CellMin < globalMinCell) globalMinCell = b.CellMin;
                if (b.CellMax > globalMaxCell) globalMaxCell = b.CellMax;
            });

            document.getElementById('sys-soh').innerText = validSohCount > 0 ? Math.round(sumSoh / validSohCount) + ' %' : 'Lade...';
            document.getElementById('sys-soc').innerText = (sumSoc / globalBatteries.length).toFixed(1) + ' %';
            document.getElementById('sys-volt').innerText = (sumVolt / globalBatteries.length).toFixed(2) + ' V';
            document.getElementById('sys-curr').innerText = sumCurr.toFixed(2) + ' A';
            document.getElementById('sys-packs').innerText = globalBatteries.length;

            if (globalMinCell < 999.0 && globalMaxCell > 0.0) {
                document.getElementById('sys-drift').innerText = Math.round((globalMaxCell - globalMinCell) * 1000) + ' mV';
            } else {
                document.getElementById('sys-drift').innerText = 'Lade...';
            }
        }

        function renderPackList() {
            let html = '';
            const groups = [...new Set(globalBatteries.map(b => b.Group))].sort((a, b) => a - b);

            groups.forEach(g => {
                const inGroup = globalBatteries.filter(b => b.Group === g);
                html += `<div class='group-title'>Gruppe ${g} (${inGroup.length} Akkus)</div><div class='pack-grid'>`;

                inGroup.forEach(bat => {
                    let alarms = [];
                    if(bat.VoltState && bat.VoltState.toLowerCase() !== 'normal') alarms.push('Volt: ' + bat.VoltState);
                    if(bat.CurrState && bat.CurrState.toLowerCase() !== 'normal') alarms.push('Strom: ' + bat.CurrState);
                    if(bat.TempState && bat.TempState.toLowerCase() !== 'normal') alarms.push('Temp: ' + bat.TempState);

                    let alarmHtml = '';
                    if(alarms.length > 0) {
                        alarmHtml = `<div class='badge badge-alarm'>⚠️ ALARM: ${alarms.join(' | ')}</div>`;
                    }
                    let balBadge = (bat.BalancingMask && bat.BalancingMask > 0) ? `<span class='badge badge-bal' title='Balancing aktiv'>BAL</span>` : '';

                    html += `
                    <div class='pack-card' onclick='openModal(${bat.Uid})'>
                        <div class='pack-title'>
                            <div>Akku G${bat.Group}-${bat.Id} ${getStatusBadge(bat.Status)}${balBadge}</div>
                            <span style='color:var(--primary)'>${bat.Soc}%</span>
                        </div>
                        <div class='pack-info'><span>Spannung:</span> <strong>${bat.Voltage.toFixed(2)} V</strong></div>
                        <div class='pack-info'><span>Strom:</span> <strong>${bat.Current.toFixed(2)} A</strong></div>
                        <div class='pack-info'><span>Temp (BMS/Zelle):</span> <strong>${bat.Temperature.toFixed(1)}°C / ${bat.CellTempMax.toFixed(1)}°C</strong></div>
                        <div class='pack-info'><span>Zell-Drift:</span> <strong>${bat.CellDelta} mV</strong></div>
                        ${alarmHtml}
                    </div>`;
                });
                html += `</div>`;
            });
            document.getElementById('pack-list').innerHTML = html;
        }

        function openModal(uid) {
            activeModalId = uid;
            loadHistory(uid);
            document.getElementById('detail-modal').style.display = 'block';
            renderModal(uid);
        }

        function closeModal(force) {
            if(force === true || force.target.id === 'detail-modal') {
                document.getElementById('detail-modal').style.display = 'none';
                activeModalId = null;
            }
        }

        function renderModal(uid) {
            const bat = globalBatteries.find(b => b.Uid === uid);
            if(!bat) return;

            let sohText = (bat.Soh > 0) ? bat.Soh + '%' : 'Lade...';
            let cyclesText = (bat.Cycles > 0 || bat.Soh > 0) ? bat.Cycles : 'Lade...';
            let metaText = `SOH: ${sohText} | Zyklen: ${cyclesText} | FW: ${bat.Firmware} | SN: ${bat.Barcode}`;
            let balBadge = (bat.BalancingMask && bat.BalancingMask > 0) ? `<span class='badge badge-bal'>BALANCING AKTIV</span>` : '';

            let html = `
                <h2 style='margin-top:0;'>Akku G${bat.Group}-${bat.Id} Details ${getStatusBadge(bat.Status)} ${balBadge}</h2>
                <div class='meta-info'><span>${bat.DeviceName}</span><span>${metaText}</span></div>

                <div class='header-grid'>
                    <div class='stat-card'><div class='stat-label'>SOC</div><div class='stat-value'>${bat.Soc}%</div></div>
                    <div class='stat-card'><div class='stat-label'>Spannung</div><div class='stat-value'>${bat.Voltage.toFixed(3)} V</div></div>
                    <div class='stat-card'><div class='stat-label'>Strom</div><div class='stat-value'>${bat.Current.toFixed(2)} A</div></div>
                    <div class='stat-card'><div class='stat-label'>Zell-Drift</div><div class='stat-value'>${bat.CellDelta} mV</div></div>
                    <div class='stat-card'><div class='stat-label'>BMS Temp</div><div class='stat-value'>${bat.Temperature.toFixed(1)} °C</div></div>
                    <div class='stat-card'><div class='stat-label'>Zell Temp</div><div class='stat-value'>${bat.CellTempMin.toFixed(1)} - ${bat.CellTempMax.toFixed(1)} °C</div></div>
                </div>

                <div class='stat-label' style='margin-bottom:10px;'>Einzelzellen${bat.CellsStale ? ' &ndash; Stand ' + bat.CellsTime.substring(11, 16) + ' Uhr (au&szlig;erhalb der Messfenster)' : ''} (Min: ${bat.CellMin.toFixed(3)} V | Max: ${bat.CellMax.toFixed(3)} V)</div>
                <div class='cells-grid'>
            `;

            Object.entries(bat.Cells).forEach(([cellId, voltage]) => {
                const bgColor = getCellColor(voltage, bat.CellMin);
                const isBal = bat.CellBalancing && bat.CellBalancing[cellId];
                html += `
                    <div class='cell${isBal ? ' cell-bal' : ''}' style='background-color: ${bgColor}'>
                        <div style='font-size:10px; opacity:0.9; margin-bottom:2px;'>Zelle ${parseInt(cellId) + 1}</div>
                        ${voltage.toFixed(3)}V
                        ${isBal ? `<div><span class='bal-tag'>BAL</span></div>` : ''}
                    </div>
                `;
            });
            html += `</div>`;

            html += renderBatteryHealth(bat.Uid);
            html += renderHistoryChart(bat.Uid);

            html += `<div class='log-section'><div class='stat-label' style='margin-bottom:10px;'>Letzte Ereignisse (Logbuch)</div>`;
            if (bat.Events && bat.Events.length > 0) {
                bat.Events.slice(-4).forEach(ev => {
                    html += `<div class='log-item'><span class='log-time'>${ev.Time}</span> ${ev.Info}</div>`;
                });
            } else {
                html += `<div class='log-item' style='color: var(--text-muted)'>Keine Einträge vorhanden (oder laden noch...).</div>`;
            }
            html += `</div>`;

            document.getElementById('modal-body').innerHTML = html;
        }
    </script>
</body>
</html>";
        }
    }
}
