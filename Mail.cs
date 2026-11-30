using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PylontechDeluxe
{
    public class SmtpReplyException : Exception
    {
        public int Code { get; private set; }
        public SmtpReplyException(int code, string text) : base(text) { Code = code; }
    }

    /// <summary>
    /// Mailversand über SMTP mit beliebigem Anbieter. Unterstützt SSL/TLS (Port 465) und STARTTLS (Port 587),
    /// Anmeldung per PLAIN oder LOGIN, UTF-8 und Anhang. Kein Zusatzpaket nötig.
    /// </summary>
    public static class Mail
    {
        public static string LastStatus = "";
        public static bool InsecureForTests = false;   // nur für automatische Tests, im Programm nie gesetzt

        // Einzelheiten zum letzten abgelehnten Server-Zertifikat (für die Fehlermeldung und die Funktion "diesem Zertifikat vertrauen")
        public static string LastCertInfo = "";
        public static string LastFailedCertSha256 = "";
        public static bool LastErrorWasCert = false;

        public static bool Configured
        {
            get { var c = Settings.Current; return !string.IsNullOrWhiteSpace(c.MailHost) && !string.IsNullOrWhiteSpace(c.MailTo); }
        }

        /// <summary>Gibt null zurück, wenn die Mail gesendet wurde, sonst eine verständliche Fehlermeldung.</summary>
        public static string Send(string subject, string body, string attachName = null, string attachText = null)
        {
            var c = Settings.Current;
            LastErrorWasCert = false;
            try
            {
                SendCore(c, subject, body, attachName, attachText);
                LastStatus = "zuletzt gesendet " + DateTime.Now.ToString("dd.MM. HH:mm");
                return null;
            }
            catch (Exception ex)
            {
                string m = Friendly(ex, c);
                LastStatus = "Fehler: " + m;
                return m;
            }
        }

        private static void SendCore(Settings c, string subject, string body, string attachName, string attachText)
        {
            LastCertInfo = ""; LastFailedCertSha256 = "";
            string host = (c.MailHost ?? "").Trim();
            if (host.Length == 0) throw new InvalidOperationException("Kein SMTP-Server eingetragen.");
            var to = (c.MailTo ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Contains("@")).ToList();
            if (to.Count == 0) throw new InvalidOperationException("Keine gültige Empfängeradresse eingetragen.");
            string from = string.IsNullOrWhiteSpace(c.MailFrom) ? (c.MailUser ?? "").Trim() : c.MailFrom.Trim();
            if (!from.Contains("@")) throw new InvalidOperationException("Absenderadresse fehlt: Der Benutzername ist keine E-Mail-Adresse. Bitte im Feld Absender eine Adresse eintragen.");

            using (var tcp = new TcpClient())
            {
                var cn = tcp.ConnectAsync(host, c.MailPort);
                if (!cn.Wait(15000)) throw new TimeoutException("Zeitüberschreitung beim Verbinden");
                tcp.ReceiveTimeout = 20000;
                tcp.SendTimeout = 20000;

                Stream st = tcp.GetStream();
                if (c.MailSecurity == "Ssl") st = Tls(st, host);

                var sm = new Smtp(st);
                sm.Expect(220);
                var caps = sm.Ehlo();

                if (c.MailSecurity == "StartTls")
                {
                    sm.Cmd("STARTTLS", 220);
                    sm = new Smtp(Tls(sm.Stream, host));
                    caps = sm.Ehlo();
                }

                if (!string.IsNullOrEmpty(c.MailUser))
                {
                    string auth = caps.FirstOrDefault(x => x.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)) ?? "";
                    if (auth.Length == 0) throw new SmtpReplyException(530, "Der Server bietet keine Anmeldung an.");
                    string pass = c.MailPassword ?? "";
                    if (auth.ToUpperInvariant().Contains("PLAIN"))
                        sm.Cmd("AUTH PLAIN " + B64("\0" + c.MailUser + "\0" + pass), 235);
                    else
                    {
                        sm.Cmd("AUTH LOGIN", 334);
                        sm.Cmd(B64(c.MailUser), 334);
                        sm.Cmd(B64(pass), 235);
                    }
                }

                sm.Cmd("MAIL FROM:<" + from + ">", 250);
                foreach (var r in to) sm.Cmd("RCPT TO:<" + r + ">", 250, 251);
                sm.Cmd("DATA", 354);
                sm.Raw(DotStuff(BuildMessage(from, to, subject, body, attachName, attachText)) + "\r\n.\r\n");
                sm.Expect(250);
                try { sm.Cmd("QUIT", 221); } catch { }
            }
        }

        // ---------- Nachricht (MIME, UTF-8) ----------
        private static string BuildMessage(string from, List<string> to, string subject, string body, string attachName, string attachText)
        {
            var sb = new StringBuilder();
            sb.Append("From: ").Append(EncWord("PylonWatch")).Append(" <").Append(from).Append(">\r\n");
            sb.Append("To: ").Append(string.Join(", ", to)).Append("\r\n");
            sb.Append("Subject: ").Append(EncWord(subject ?? "")).Append("\r\n");
            string off = DateTimeOffset.Now.ToString("zzz", CultureInfo.InvariantCulture).Replace(":", "");
            sb.Append("Date: ").Append(DateTimeOffset.Now.ToString("ddd, dd MMM yyyy HH:mm:ss", CultureInfo.InvariantCulture)).Append(' ').Append(off).Append("\r\n");
            sb.Append("Message-ID: <").Append(Guid.NewGuid().ToString("N")).Append("@pylonwatch>\r\n");
            sb.Append("MIME-Version: 1.0\r\n");

            if (string.IsNullOrEmpty(attachName))
            {
                sb.Append("Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n");
                sb.Append(Wrap(body));
            }
            else
            {
                string b = "=_pw_" + Guid.NewGuid().ToString("N");
                sb.Append("Content-Type: multipart/mixed; boundary=\"").Append(b).Append("\"\r\n\r\n");
                sb.Append("--").Append(b).Append("\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n");
                sb.Append(Wrap(body)).Append("\r\n");
                sb.Append("--").Append(b).Append("\r\nContent-Type: text/plain; charset=utf-8; name=\"").Append(attachName).Append("\"\r\n");
                sb.Append("Content-Disposition: attachment; filename=\"").Append(attachName).Append("\"\r\nContent-Transfer-Encoding: base64\r\n\r\n");
                sb.Append(Wrap(attachText ?? "")).Append("\r\n");
                sb.Append("--").Append(b).Append("--");
            }
            return sb.ToString();
        }

        private static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        private static string EncWord(string s) { return "=?UTF-8?B?" + B64(s) + "?="; }

        private static string Wrap(string text)
        {
            string b = Convert.ToBase64String(Encoding.UTF8.GetBytes(text ?? ""));
            var sb = new StringBuilder();
            for (int i = 0; i < b.Length; i += 76) { if (i > 0) sb.Append("\r\n"); sb.Append(b, i, Math.Min(76, b.Length - i)); }
            return sb.ToString();
        }

        private static string DotStuff(string msg)
        {
            return string.Join("\r\n", msg.Split(new[] { "\r\n" }, StringSplitOptions.None).Select(l => l.StartsWith(".") ? "." + l : l));
        }

        private static string Sha256Of(X509Certificate cert)
        {
            if (cert == null) return "";
            return BitConverter.ToString(SHA256.HashData(cert.GetRawCertData())).Replace("-", "");
        }

        private static Stream Tls(Stream inner, string host)
        {
            var ssl = new SslStream(inner, false, (s, cert, chain, errors) =>
            {
                if (errors == SslPolicyErrors.None || InsecureForTests) return true;

                string sha = Sha256Of(cert);
                // Zertifikat, dem der Anwender ausdrücklich vertraut (Fingerabdruck stimmt exakt überein)
                string pin = (Settings.Current.MailTrustedCertSha256 ?? "").Replace(":", "").Replace(" ", "");
                if (pin.Length > 0 && string.Equals(pin, sha, StringComparison.OrdinalIgnoreCase)) return true;

                // Genau festhalten, was nicht stimmt
                var sb = new StringBuilder();
                sb.Append("Prüfergebnis: ").Append(errors);
                if (chain != null)
                    foreach (var st in chain.ChainStatus)
                        sb.Append("; ").Append(st.Status).Append(" (").Append((st.StatusInformation ?? "").Trim()).Append(")");
                try
                {
                    var c2 = new X509Certificate2(cert);
                    sb.Append(". Zertifikat für ").Append(c2.GetNameInfo(X509NameType.SimpleName, false))
                      .Append(", Aussteller ").Append(c2.GetNameInfo(X509NameType.SimpleName, true))
                      .Append(", gültig ").Append(c2.NotBefore.ToString("yyyy-MM-dd")).Append(" bis ").Append(c2.NotAfter.ToString("yyyy-MM-dd"));
                }
                catch { }
                sb.Append(". Angefragter Server: ").Append(host).Append(". Datum und Uhrzeit dieses Geräts: ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                LastCertInfo = sb.ToString();
                LastFailedCertSha256 = sha;
                return false;
            });
            ssl.AuthenticateAsClient(host);
            return ssl;
        }

        // ---------- verständliche Fehlertexte ----------
        private static string Friendly(Exception ex, Settings c)
        {
            var s = ex as SmtpReplyException;
            if (s != null)
            {
                if (s.Code == 535 || s.Code == 534 || s.Code == 454)
                    return "Anmeldung abgelehnt (Benutzername oder Passwort falsch). Bei Gmail, iCloud und Yahoo muss ein App-Passwort verwendet werden. Bei GMX und web.de muss in den Postfach-Einstellungen der Zugriff für externe Programme erlaubt sein. Antwort des Servers: " + s.Message;
                if (s.Code == 530 || s.Code == 538)
                    return "Der Server verlangt Anmeldung oder Verschlüsselung. Bitte Port und Verschlüsselung prüfen (465 = SSL/TLS, 587 = STARTTLS). Antwort des Servers: " + s.Message;
                if (s.Code == 550 || s.Code == 551 || s.Code == 553 || s.Code == 554 || s.Code == 501 || s.Code == 511)
                    return "Absender oder Empfänger wurde vom Server abgelehnt. Bitte die Adressen prüfen (viele Anbieter erlauben nur die eigene Adresse als Absender). Antwort des Servers: " + s.Message;
                return "Antwort des Servers (" + s.Code + "): " + s.Message;
            }
            if (ex is AuthenticationException)
            {
                LastErrorWasCert = !string.IsNullOrEmpty(LastFailedCertSha256) && !string.IsNullOrEmpty(LastCertInfo);
                string hint = "";
                string ci = LastCertInfo ?? "";
                if (ci.Contains("NotTimeValid")) hint = " Das Zertifikat gilt laut Datum dieses Geräts nicht: Bitte Datum und Uhrzeit des Raspberry Pi prüfen (Befehl: date).";
                else if (ci.Contains("UntrustedRoot") || ci.Contains("PartialChain")) hint = " Diesem Gerät fehlt vermutlich das Stammzertifikat des Ausstellers. Du kannst dem Zertifikat dieses Servers gezielt vertrauen (Knopf unten).";
                else if (ci.Contains("NameMismatch")) hint = " Der Servername passt nicht zum Zertifikat. Bitte den SMTP-Servernamen prüfen.";
                if (LastErrorWasCert)
                    return "Das Zertifikat des Mailservers wurde abgelehnt. " + ci + "." + hint + " (465 = SSL/TLS, 587 = STARTTLS)";
                return "Die sichere Verbindung zum Server konnte nicht aufgebaut werden (Verschlüsselungsart). Bitte Port und Verschlüsselung prüfen (465 = SSL/TLS, 587 = STARTTLS). Details: " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message);
            }
            if (ex is TimeoutException || ex is SocketException || ex is IOException || ex is AggregateException)
            {
                string d = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return "Keine Verbindung zum Server " + c.MailHost + ":" + c.MailPort + " (" + d + "). Bitte Servername, Port, Verschlüsselung und Internetverbindung prüfen.";
            }
            return ex.Message;
        }

        // ---------- einfacher SMTP-Dialog ----------
        private class Smtp
        {
            public Stream Stream { get; private set; }
            private readonly StreamReader _r;
            private readonly byte[] _nl = Encoding.ASCII.GetBytes("\r\n");

            public Smtp(Stream s)
            {
                Stream = s;
                _r = new StreamReader(s, Encoding.UTF8, false, 4096, true);
            }

            public void Raw(string text)
            {
                var b = Encoding.UTF8.GetBytes(text);
                Stream.Write(b, 0, b.Length);
                Stream.Flush();
            }

            public SmtpReply Read()
            {
                var lines = new List<string>();
                int code = 0;
                while (true)
                {
                    string line = _r.ReadLine();
                    if (line == null) throw new IOException("Verbindung vom Server beendet");
                    if (line.Length < 3 || !int.TryParse(line.Substring(0, 3), out code)) throw new IOException("Unerwartete Antwort: " + line);
                    lines.Add(line.Length > 4 ? line.Substring(4) : "");
                    if (line.Length == 3 || line[3] != '-') break;
                }
                return new SmtpReply { Code = code, Lines = lines };
            }

            public void Expect(params int[] ok)
            {
                var r = Read();
                if (!ok.Contains(r.Code)) throw new SmtpReplyException(r.Code, string.Join(" ", r.Lines));
            }

            public void Cmd(string line, params int[] ok)
            {
                Raw(line + "\r\n");
                Expect(ok);
            }

            public List<string> Ehlo()
            {
                Raw("EHLO pylonwatch\r\n");
                var r = Read();
                if (r.Code != 250) throw new SmtpReplyException(r.Code, string.Join(" ", r.Lines));
                return r.Lines;
            }
        }

        private class SmtpReply { public int Code; public List<string> Lines; }
    }
}
