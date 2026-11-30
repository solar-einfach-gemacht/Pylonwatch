using System;
using System.Collections.Generic;

namespace PylontechDeluxe
{
    public struct WindowDecision
    {
        public bool Allowed;          // darf jetzt gemessen werden?
        public int IntervalMinutes;   // gewünschter Abstand zwischen zwei Messungen
    }

    /// <summary>
    /// Entscheidet, ob und wie oft in einem SOC-Fenster gemessen wird.
    /// Pro Akku (bzw. für das Gesamtsystem) gibt es "Durchgänge" durch ein Fenster:
    ///  - Ein Durchgang beginnt, wenn der SOC in ein Fenster kommt. Gemessen wird im normalen Takt (SampleIntervalMinutes).
    ///  - Nach WindowMaxMinutes im Fenster oder FullMaxMinutes bei 100 % wird auf den langsamen Takt (SlowSampleMinutes)
    ///    umgeschaltet, oder ganz pausiert, wenn dieser auf 0 steht.
    ///  - Ein neuer Durchgang beginnt, wenn der SOC das Fenster verlässt (mit 2 Punkten Toleranz) oder ein neuer Kalendertag beginnt.
    /// </summary>
    public static class WindowTracker
    {
        private class State
        {
            public int Window = -1;
            public DateTime Entered;
            public DateTime? At100;
            public bool Slow;
        }

        private static readonly Dictionary<string, State> _states = new Dictionary<string, State>();
        private static readonly object _lock = new object();

        /// <summary>Muss bei jeder SOC-Messung aufgerufen werden.</summary>
        public static WindowDecision Check(string key, int soc, DateTime now)
        {
            var c = Settings.Current;
            lock (_lock)
            {
                State st;
                if (!_states.TryGetValue(key, out st)) { st = new State(); _states[key] = st; }

                // laufender Durchgang endet: SOC hat das Fenster verlassen oder ein neuer Tag hat begonnen
                if (st.Window >= 0 && (now.Date != st.Entered.Date || !c.InWindow(st.Window, soc, 2)))
                    st = _states[key] = new State();

                if (st.Window < 0)
                {
                    int w = c.WindowIndexOf(soc);
                    if (w < 0) return new WindowDecision { Allowed = false, IntervalMinutes = c.SampleIntervalMinutes };
                    st.Window = w;
                    st.Entered = now;
                }

                if (soc >= 100 && !st.At100.HasValue) st.At100 = now;
                if (!st.Slow &&
                    ((c.WindowMaxMinutes > 0 && (now - st.Entered).TotalMinutes >= c.WindowMaxMinutes) ||
                     (c.FullMaxMinutes > 0 && st.At100.HasValue && (now - st.At100.Value).TotalMinutes >= c.FullMaxMinutes)))
                    st.Slow = true;

                if (!c.InWindow(st.Window, soc, 0))
                    return new WindowDecision { Allowed = false, IntervalMinutes = c.SampleIntervalMinutes };
                if (!st.Slow)
                    return new WindowDecision { Allowed = true, IntervalMinutes = c.SampleIntervalMinutes };
                if (c.SlowSampleMinutes > 0)
                    return new WindowDecision { Allowed = true, IntervalMinutes = Math.Max(c.SampleIntervalMinutes, c.SlowSampleMinutes) };
                return new WindowDecision { Allowed = false, IntervalMinutes = c.SampleIntervalMinutes };
            }
        }
    }
}
