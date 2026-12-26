using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BatteryWatch
{
    /// <summary>配置与路径。优先便携模式：程序所在目录可写则数据放在旁边，否则回落到 %LOCALAPPDATA%。</summary>
    internal sealed class Config
    {
        public int IntervalSeconds = 60;
        public int DesignCapacity = 96900;
        public int Language;              // 0 = 中文，1 = English
        public string DataDir = "";
        public int CheckHour = 9;         // 每日体检的整点（0–23）
        public string LastCheck = "";     // 最近一次体检日期 yyyy-MM-dd
        public bool CheckEnabled = true;  // 每日体检开关

        // 两张图表各自的指标与时间范围（0=6h 1=24h 2=7d 3=30d 4=全部）
        public int Chart1Metric = 0;
        public int Chart1Range = 1;
        public int Chart2Metric = 3;
        public int Chart2Range = 3;
        public bool PctFixed;           // 电量图是否固定 0–100%（默认自动收紧）

        public static Config Current = new Config();
        public static string Root = "";
        public static string SettingsPath = "";

        public static string ExeDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar); }
        }

        public static string CsvPath
        {
            get { return Path.Combine(Current.DataDir, "battery.csv"); }
        }

        public static string LocalFallback
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BatteryWatch");
            }
        }

        public static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".bw_probe");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        public static void Init()
        {
            string exe = ExeDir;
            Root = CanWrite(exe) ? exe : LocalFallback;
            SettingsPath = Path.Combine(Root, "settings.ini");

            Current = Load();
            if (string.IsNullOrEmpty(Current.DataDir))
                Current.DataDir = Path.Combine(Root, "Data");
            if (!CanWrite(Current.DataDir))
            {
                Current.DataDir = Path.Combine(LocalFallback, "Data");
                CanWrite(Current.DataDir);
            }

            MigrateOldData();
        }

        /// <summary>把旧版本存放在 %LOCALAPPDATA%\BatteryWatch 的记录迁移过来，只做一次。</summary>
        private static void MigrateOldData()
        {
            try
            {
                string oldCsv = Path.Combine(LocalFallback, "battery.csv");
                string newCsv = CsvPath;
                if (!File.Exists(oldCsv)) return;
                if (File.Exists(newCsv)) return;
                if (string.Equals(Path.GetFullPath(oldCsv), Path.GetFullPath(newCsv), StringComparison.OrdinalIgnoreCase)) return;
                Directory.CreateDirectory(Current.DataDir);
                File.Copy(oldCsv, newCsv, false);
            }
            catch { }
        }

        public static bool TrySetDataDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            if (!CanWrite(dir)) return false;
            Current.DataDir = dir;
            return true;
        }

        private static Config Load()
        {
            Config c = new Config();
            try
            {
                if (!File.Exists(SettingsPath)) return c;
                foreach (string line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    int n;
                    switch (k)
                    {
                        case "interval":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 5 && n <= 3600)
                                c.IntervalSeconds = n;
                            break;
                        case "design":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0)
                                c.DesignCapacity = n;
                            break;
                        case "lang":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && (n == 0 || n == 1))
                                c.Language = n;
                            break;
                        case "datadir":
                            c.DataDir = v;
                            break;
                        case "checkhour":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 23)
                                c.CheckHour = n;
                            break;
                        case "lastcheck":
                            c.LastCheck = v;
                            break;
                        case "checkenabled":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                                c.CheckEnabled = n != 0;
                            break;
                        case "m1":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 5)
                                c.Chart1Metric = n;
                            break;
                        case "r1":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 4)
                                c.Chart1Range = n;
                            break;
                        case "m2":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 5)
                                c.Chart2Metric = n;
                            break;
                        case "r2":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 4)
                                c.Chart2Range = n;
                            break;
                        case "pctfixed":
                            if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                                c.PctFixed = n != 0;
                            break;
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Root);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("interval=" + IntervalSeconds.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("design=" + DesignCapacity.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("lang=" + Language.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("datadir=" + DataDir);
                sb.AppendLine("checkhour=" + CheckHour.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("checkenabled=" + (CheckEnabled ? "1" : "0"));
                sb.AppendLine("lastcheck=" + LastCheck);
                sb.AppendLine("m1=" + Chart1Metric.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("r1=" + Chart1Range.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("m2=" + Chart2Metric.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("r2=" + Chart2Range.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("pctfixed=" + (PctFixed ? "1" : "0"));
                File.WriteAllText(SettingsPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
