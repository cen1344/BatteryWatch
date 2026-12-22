using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BatteryWatch
{
    /// <summary>CSV 追加存储（UTF-8 带 BOM，Excel 可直接打开）。</summary>
    internal static class Store
    {
        private const string Header =
            "time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct";

        public static string StateCode(Sample s)
        {
            if (s.Charging) return s.Percent >= 99 ? "FULL" : "CHG";
            if (s.Rate < 0) return "DIS";
            return s.AC ? "AC" : "IDLE";
        }

        public static string StateText(Sample s)
        {
            if (s.Charging) return s.Percent >= 99 ? Lang.T("state.full") : Lang.T("state.charging");
            if (s.Rate < 0) return Lang.T("state.discharging");
            return s.AC ? Lang.T("state.ac") : Lang.T("state.idle");
        }

        public static void Append(Sample s)
        {
            try
            {
                Directory.CreateDirectory(Config.Current.DataDir);
                string path = Config.CsvPath;
                bool exists = File.Exists(path);
                StringBuilder sb = new StringBuilder();
                if (!exists) sb.AppendLine(Header);
                sb.Append(s.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.Percent.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.AC ? "AC" : "BAT").Append(',');
                sb.Append(StateCode(s)).Append(',');
                sb.Append(s.Remaining.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.Full.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.Design.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.Rate.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.Voltage.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(s.HealthPercent.ToString("0.0", CultureInfo.InvariantCulture));
                sb.AppendLine();
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(exists));
            }
            catch { }
        }

        public static List<Sample> Load(int maxRows)
        {
            List<Sample> list = new List<Sample>();
            if (maxRows < 1) maxRows = 1;
            string path = Config.CsvPath;
            if (!File.Exists(path)) return list;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    sr.ReadLine();
                    Queue<string> q = new Queue<string>();
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        q.Enqueue(line);
                        if (q.Count > maxRows) q.Dequeue();
                    }
                    foreach (string l in q)
                    {
                        Sample sm = Parse(l);
                        if (sm != null) list.Add(sm);
                    }
                }
            }
            catch { }
            return list;
        }

        public static int CountLines()
        {
            string path = Config.CsvPath;
            int n = 0;
            try
            {
                if (!File.Exists(path)) return 0;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    while (sr.ReadLine() != null) n++;
                }
            }
            catch { }
            return n > 0 ? n - 1 : 0;
        }

        private static Sample Parse(string line)
        {
            string[] p = line.Split(',');
            if (p.Length < 10) return null;
            DateTime t;
            if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out t)) return null;

            Sample s = new Sample();
            s.Time = t;
            s.Percent = ParseInt(p[1], -1);
            s.AC = p[2] == "AC" || p[2] == "交流";
            string st = p[3];
            s.Charging = st == "CHG" || st == "FULL" || st == "充电中" || st == "已充满";
            s.Remaining = ParseInt(p[4], 0);
            s.Full = ParseInt(p[5], 0);
            s.Design = ParseInt(p[6], 0);
            s.Rate = ParseInt(p[7], 0);
            s.Voltage = ParseInt(p[8], 0);
            return s;
        }

        private static int ParseInt(string s, int fallback)
        {
            int n;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            return fallback;
        }
    }
}
