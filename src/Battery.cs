using System;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;

namespace BatteryWatch
{
    internal sealed class Sample
    {
        public DateTime Time;
        public int Percent = -1;
        public bool AC;
        public bool Charging;
        public int Remaining;
        public int Full;
        public int Design;
        public int Rate;        // mW，充电为正，放电为负
        public int Voltage;     // mV
        public double TempC = double.NaN;   // 摄氏度；NaN = 电池未上报
        public bool HasWmi;

        public double HealthPercent
        {
            get { return (Full > 0 && Design > 0) ? (Full * 100.0 / Design) : 0; }
        }

        public double Watts
        {
            get { return Math.Abs(Rate) / 1000.0; }
        }

        public bool HasTemp
        {
            get { return !double.IsNaN(TempC); }
        }
    }

    /// <summary>通过 Win32 + WMI 读取电池状态，任何字段读不到都不会抛异常。</summary>
    internal static class Battery
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte Reserved1;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(ref POWER_STATUS status);

        private static DateTime _designStamp = DateTime.MinValue;

        private static int ToInt(object v)
        {
            if (v == null) return 0;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        public static Sample Read(int designFallback)
        {
            Sample s = new Sample();
            s.Time = DateTime.Now;
            s.Design = designFallback;

            POWER_STATUS ps = new POWER_STATUS();
            if (GetSystemPowerStatus(ref ps))
            {
                s.AC = ps.ACLineStatus == 1;
                s.Percent = ps.BatteryLifePercent == 255 ? -1 : (int)ps.BatteryLifePercent;
                s.Charging = (ps.BatteryFlag & 8) != 0;
            }

            ReadStatus(s);
            ReadFullCapacity(s);
            // 设计容量基本不变，6 小时查一次即可，省掉每轮的 WMI 查询开销
            if (s.Design <= 0 || (DateTime.Now - _designStamp).TotalHours > 6) ReadDesignCapacity(s);
            ReadTemperature(s);

            if (s.Percent < 0 && s.Remaining > 0 && s.Full > 0)
                s.Percent = (int)Math.Round(s.Remaining * 100.0 / s.Full);

            return s;
        }

        /// <summary>
        /// BatteryStatus：容量、充放功率、电压。注意不能把 Temperature 塞进同一条 SELECT——
        /// 部分机型（如这台 Inspiron 7591）没有该属性，整条查询会直接失败，其它字段也一起丢。
        /// </summary>
        private static void ReadStatus(Sample s)
        {
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher("root\\wmi",
                    "SELECT RemainingCapacity,ChargeRate,DischargeRate,Voltage FROM BatteryStatus");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo)
                        {
                            s.Remaining = ToInt(mo["RemainingCapacity"]);
                            int cr = ToInt(mo["ChargeRate"]);
                            int dr = ToInt(mo["DischargeRate"]);
                            s.Rate = cr > 0 ? cr : -dr;
                            s.Voltage = ToInt(mo["Voltage"]);
                            s.HasWmi = true;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>温度单独查，机型不支持就算了（NaN），不影响主数据。连续 3 次读不到就整轮跳过，省 WMI 开销。</summary>
        private static void ReadTemperature(Sample s)
        {
            if (_tempFailures >= 3) return;
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher("root\\wmi",
                    "SELECT Temperature FROM BatteryStatus");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo)
                        {
                            s.TempC = ParseTemperature(ToInt(mo["Temperature"]));
                            break;
                        }
                    }
                }
            }
            catch { }
            if (s.HasTemp) _tempFailures = 0;
            else if (_tempFailures < 3) _tempFailures++;
        }

        private static int _tempFailures;

        private static void ReadFullCapacity(Sample s)
        {
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher("root\\wmi",
                    "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo) { s.Full = ToInt(mo["FullChargedCapacity"]); break; }
                    }
                }
            }
            catch { }
        }

        private static void ReadDesignCapacity(Sample s)
        {
            // 部分第三方电池不实现该字段，读不到就沿用配置里的设计容量
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher("root\\wmi",
                    "SELECT DesignedCapacity FROM BatteryStaticData");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo)
                        {
                            int d = ToInt(mo["DesignedCapacity"]);
                            if (d > 0) { s.Design = d; _designStamp = DateTime.Now; }
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// ACPI 规范的 Temperature 单位是 0.1 K（如 2982 = 25.05 ℃）；
        /// 少数固件直接给摄氏度（5–100）。两种都兼容，0 或离谱值视为未上报。
        /// </summary>
        private static double ParseTemperature(int raw)
        {
            if (raw >= 2000 && raw <= 4000)
            {
                double c = raw / 10.0 - 273.15;
                if (c > -30 && c < 120) return Math.Round(c, 1);
            }
            else if (raw >= 5 && raw <= 100)
            {
                return Math.Round((double)raw, 1);
            }
            return double.NaN;
        }
    }
}
