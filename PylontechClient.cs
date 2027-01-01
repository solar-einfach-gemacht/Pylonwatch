using System;
using System.IO.Ports;
using System.Threading;

namespace PylontechDeluxe
{
    public class PylontechClient
    {
        private SerialPort _port;

        public PylontechClient(string portName)
        {
            // Standard-Geschwindigkeit (115200 Baud) für C-Serie.
            // Ältere US-Modelle (ohne 'C') werden bei Bedarf automatisch über 1200 Baud geweckt.
            _port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One);

            _port.ReadTimeout = 1000;
            _port.WriteTimeout = 1000;
        }

        public void Connect()
        {
            if (!_port.IsOpen)
            {
                _port.Open();
            }
        }

        public void Disconnect()
        {
            if (_port.IsOpen)
            {
                _port.Close();
            }
        }

        private string SendRaw(string command, int delayMs)
        {
            _port.DiscardInBuffer();

            // Aufweck-Signal senden (leeres Enter mit Carriage Return + Linefeed)
            _port.Write("\r\n");
            Thread.Sleep(100);

            // Echten Befehl senden
            _port.Write(command + "\r\n");
            Thread.Sleep(delayMs);

            string response = "";
            if (_port.BytesToRead > 0)
            {
                response = _port.ReadExisting();
            }
            return response;
        }

        private void WakeLegacy1200Baud()
        {
            try
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Keine Antwort auf 115200 Baud – sende 1200-Baud-Weckruf (US-Serie ohne C)...");
                _port.BaudRate = 1200;
                Thread.Sleep(100);
                _port.DiscardInBuffer();

                // Offizieller Pylontech-Umschaltbefehl (1200 -> 115200 Baud Konsole)
                _port.Write("~20014682C0048520FCC3\r");
                Thread.Sleep(400);
            }
            finally
            {
                // Immer sicher zurück auf 115200 Baud schalten
                _port.BaudRate = 115200;
                Thread.Sleep(200);
                _port.DiscardInBuffer();
            }
        }

        public string SendCommand(string command, int delayMs = 1000)
        {
            if (!_port.IsOpen) return "";

            try
            {
                string response = SendRaw(command, delayMs);

                // Automatischer Fallback nur bei leerer/ungültiger 'pwr'-Antwort (schont C-Modelle)
                if (command.Equals("pwr", StringComparison.OrdinalIgnoreCase) &&
                    (string.IsNullOrWhiteSpace(response) ||
                     (response.IndexOf("Power", StringComparison.OrdinalIgnoreCase) < 0 &&
                      response.IndexOf("Volt", StringComparison.OrdinalIgnoreCase) < 0)))
                {
                    WakeLegacy1200Baud();
                    response = SendRaw(command, delayMs);
                }

                return response;
            }
            catch
            {
                return "";
            }
        }
    }
}
