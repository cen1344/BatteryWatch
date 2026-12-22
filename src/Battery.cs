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
        public int Rate;      // mW，充电为正，放电为负
        public int Voltage;   // mV
        public bool HasWmi;

        public double HealthPercent
        {
            get { return (Full > 0 && Design > 0) ? (Full * 100.0 / Design) : 0; }
        }

        public double Watts
        {
            get { return Math.Abs(Rate) / 1000.0; }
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

            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT RemainingCapacity,ChargeRate,DischargeRate,Voltage FROM BatteryStatus");
                using (se)
                {
                    foreach (ManagementObject mo in se.Get())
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

            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
                using (se)
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo) { s.Full = ToInt(mo["FullChargedCapacity"]); break; }
                    }
                }
            }
            catch { }

            // 部分第三方电池不实现该字段，读不到就沿用配置里的设计容量
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT DesignedCapacity FROM BatteryStaticData");
                using (se)
                {
                    foreach (ManagementObject mo in se.Get())
                    {
                        using (mo)
                        {
                            int d = ToInt(mo["DesignedCapacity"]);
                            if (d > 0) s.Design = d;
                            break;
                        }
                    }
                }
            }
            catch { }

            if (s.Percent < 0 && s.Remaining > 0 && s.Full > 0)
                s.Percent = (int)Math.Round(s.Remaining * 100.0 / s.Full);

            return s;
        }
    }
}
