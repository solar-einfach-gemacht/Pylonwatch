using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Runtime.InteropServices;

namespace PylontechDeluxe
{
    public static class AppInfo
    {
        /// <summary>Versionsnummer des Programms (z. B. 1.0.0), bei selbst gebauten Versionen "0.0.0-dev".</summary>
        public static string Version
        {
            get
            {
                try
                {
                    var attr = (System.Reflection.AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(
                        System.Reflection.Assembly.GetExecutingAssembly(), typeof(System.Reflection.AssemblyInformationalVersionAttribute));
                    string v = attr != null ? attr.InformationalVersion : "dev";
                    int i = v.IndexOf('+');
                    return i > 0 ? v.Substring(0, i) : v;
                }
                catch { return "dev"; }
            }
        }
    }

    public static class Platform
    {
        public static bool IsWindows { get { return RuntimeInformation.IsOSPlatform(OSPlatform.Windows); } }

        /// <summary>
        /// Windows: COM-Ports. Linux: bevorzugt /dev/serial/by-id/... (stabil, enthält die Seriennummer des Adapters),
        /// dazu /dev/ttyUSB* und /dev/ttyACM*.
        /// </summary>
        public static string[] ListPorts()
        {
            var list = new List<string>();
            try
            {
                if (IsWindows)
                {
                    list.AddRange(SerialPort.GetPortNames());
                }
                else
                {
                    var covered = new HashSet<string>();
                    string byId = "/dev/serial/by-id";
                    if (Directory.Exists(byId))
                    {
                        foreach (var e in Directory.GetFileSystemEntries(byId).OrderBy(x => x))
                        {
                            list.Add(e);
                            try
                            {
                                var t = new FileInfo(e).ResolveLinkTarget(true);
                                if (t != null) covered.Add(t.FullName);
                            }
                            catch { }
                        }
                    }
                    foreach (var pattern in new[] { "ttyUSB*", "ttyACM*" })
                        foreach (var e in Directory.GetFiles("/dev", pattern).OrderBy(x => x))
                            if (!covered.Contains(e)) list.Add(e);
                }
            }
            catch { }
            return list.Distinct().ToArray();
        }
    }
}
