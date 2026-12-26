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
            "time,percent,source,state,remaining_mWh,full_mWh,design_mWh,rate_mW,voltage_mV,health_pct,temp_c";

        /// <summary>最近一次写入失败的原因，供界面提示（成功写入会清空）。</summary>
        public static string LastError = "";

        // 行数缓存：靠单实例互斥保证只有本进程写文件，长度一致就认为缓存可用
        private static int _cachedRows = -1;
        private static long _cachedLength = -1;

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

        /// <summary>
        /// 追加一行。用 FileShare.ReadWrite 打开（Excel/杀软临时占用不会再静默丢数据），失败重试一次。
        /// </summary>
        public static bool Append(Sample s)
        {
            string line = FormatLine(s);
            string path = Config.CsvPath;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(Config.Current.DataDir);
                    bool exists = File.Exists(path);
                    using (FileStream fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    using (StreamWriter w = new StreamWriter(fs, new UTF8Encoding(exists ? false : true)))
                    {
                        if (!exists) w.WriteLine(Header);
                        w.WriteLine(line);
                    }

                    LastError = "";
                    try
                    {
                        FileInfo fi = new FileInfo(path);
                        if (_cachedRows >= 0) _cachedRows++;
                        _cachedLength = fi.Exists ? fi.Length : -1;
                    }
                    catch { _cachedRows = -1; _cachedLength = -1; }
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    if (attempt == 0) System.Threading.Thread.Sleep(150);
                }
            }
            _cachedRows = -1;
            _cachedLength = -1;
            return false;
        }

        private static string FormatLine(Sample s)
        {
            StringBuilder sb = new StringBuilder(96);
            sb.Append(s.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Percent.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.AC ? "AC" : "BAT").Append(',');
            sb.Append(StateCode(s)).Append(',');
            sb.Append(s.Remaining.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Full.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Design.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Rate.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.Voltage.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.HealthPercent.ToString("0.0", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(s.HasTemp ? s.TempC.ToString("0.0", CultureInfo.InvariantCulture) : "");
            return sb.ToString();
        }

        /// <summary>只读文件尾部（默认约 1.5 MB），用于界面曲线与表格。</summary>
        public static List<Sample> LoadTail(int maxRows, int maxBytes)
        {
            List<Sample> list = new List<Sample>();
            if (maxRows < 1) maxRows = 1;
            if (maxBytes < 65536) maxBytes = 65536;
            string path = Config.CsvPath;
            if (!File.Exists(path)) return list;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long start = fs.Length - maxBytes;
                    if (start < 0) start = 0;
                    fs.Seek(start, SeekOrigin.Begin);
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    {
                        if (start > 0) sr.ReadLine();   // 丢掉可能被截断的半行

                        Queue<string> q = new Queue<string>();
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            if (line.Length == 0 || line.StartsWith("time,")) continue;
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
            }
            catch { }
            return list;
        }

        /// <summary>读取指定时间之后的数据（报告、体检用，会全量扫描但只在内存保留命中行）。</summary>
        public static List<Sample> LoadSince(DateTime from, int maxRows)
        {
            List<Sample> list = new List<Sample>();
            if (maxRows < 1) maxRows = 1000;
            string path = Config.CsvPath;
            if (!File.Exists(path)) return list;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    sr.ReadLine();
                    Queue<string> q = new Queue<string>();
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        Sample sm = Parse(line);
                        if (sm == null) continue;
                        if (from != DateTime.MinValue && sm.Time < from) continue;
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

        public static List<Sample> Load(int maxRows)
        {
            return LoadSince(DateTime.MinValue, maxRows);
        }

        /// <summary>流式导出，按 from 过滤；返回写入的数据行数（不含表头）。</summary>
        public static int ExportCsv(string target, DateTime from)
        {
            int n = 0;
            string path = Config.CsvPath;
            using (FileStream src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(src, Encoding.UTF8))
            using (StreamWriter w = new StreamWriter(target, false, new UTF8Encoding(true)))
            {
                string head = sr.ReadLine();
                w.WriteLine(string.IsNullOrEmpty(head) ? Header : head);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    Sample s = Parse(line);
                    if (s == null) continue;
                    if (from != DateTime.MinValue && s.Time < from) continue;
                    w.WriteLine(line);
                    n++;
                }
            }
            return n;
        }

        /// <summary>数据行数（不含表头），带缓存，避免每分钟全量扫盘。</summary>
        public static int RowCount()
        {
            string path = Config.CsvPath;
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists)
                {
                    _cachedRows = 0;
                    _cachedLength = 0;
                    return 0;
                }
                if (_cachedRows < 0 || _cachedLength != fi.Length)
                {
                    _cachedRows = CountLines();
                    _cachedLength = fi.Length;
                }
                return _cachedRows;
            }
            catch { return 0; }
        }

        public static void ResetCache()
        {
            _cachedRows = -1;
            _cachedLength = -1;
        }

        /// <summary>全量数行（仅供缓存失效时使用）。</summary>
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

        internal static Sample Parse(string line)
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
            // 固件偶发 int 极值/乱码（如 -2147483648 mW），按物理上限钳掉，避免图表被拉飞
            if (s.Rate < -1000000 || s.Rate > 1000000) s.Rate = 0;   // >1000 W 不可能是本机
            if (s.Voltage < 0 || s.Voltage > 100000) s.Voltage = 0;  // >100 V 非法
            if (p.Length > 10)                       // 旧文件只有 10 列，温度留空
            {
                double d;
                if (double.TryParse(p[10], NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    s.TempC = d;
            }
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
