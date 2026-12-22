using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWatch
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool freshSettings = !File.Exists(Path.Combine(Config.ExeDir, "settings.ini"));

            Config.Init();
            Lang.Current = Config.Current.Language;

            // 首次运行时把真实设计容量写进配置（第三方电池可能读不到，读不到就保持默认）
            if (freshSettings)
            {
                Sample probe = Battery.Read(0);
                if (probe.Design > 0)
                {
                    Config.Current.DesignCapacity = probe.Design;
                    Config.Current.Save();
                }
            }

            if (HasArg(args, "--selftest")) { SelfTest(); return; }
            if (HasArg(args, "--report"))
            {
                string path = ArgValue(args, "--report");
                if (string.IsNullOrEmpty(path))
                    path = Path.Combine(Config.Current.DataDir,
                        "battery-report-" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".html");
                try { Report.Generate(path); }
                catch (Exception ex) { WriteLog("report failed: " + ex); }
                return;
            }

            bool created;
            using (Mutex mutex = new Mutex(true, "BatteryWatch_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show(Lang.T("msg.single"), Lang.T("msg.title"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs ex)
                {
                    WriteLog("ui exception: " + ex.Exception, false);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ex)
                {
                    WriteLog("fatal: " + ex.ExceptionObject, false);
                };
                Application.Run(new MainForm(HasArg(args, "--minimized")));
            }
        }

        /// <summary>自检：读一次电池、写一份 CSV 试写、生成报告，结果落到 selftest.txt。</summary>
        private static void SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                Sample s = Battery.Read(Config.Current.DesignCapacity);
                sb.AppendLine("percent=" + s.Percent);
                sb.AppendLine("ac=" + s.AC);
                sb.AppendLine("charging=" + s.Charging);
                sb.AppendLine("remaining_mWh=" + s.Remaining);
                sb.AppendLine("full_mWh=" + s.Full);
                sb.AppendLine("design_mWh=" + s.Design);
                sb.AppendLine("rate_mW=" + s.Rate);
                sb.AppendLine("voltage_mV=" + s.Voltage);
                sb.AppendLine("hasWmi=" + s.HasWmi);
                sb.AppendLine("health=" + s.HealthPercent.ToString("0.0", CultureInfo.InvariantCulture));
                sb.AppendLine("state=" + Store.StateText(s));
                sb.AppendLine("csv=" + Config.CsvPath);
                sb.AppendLine("rows=" + Store.CountLines());
                string probe = Path.Combine(Config.Current.DataDir, "selftest-report.html");
                Report.Generate(probe);
                sb.AppendLine("report=" + probe + " (" + new FileInfo(probe).Length.ToString(CultureInfo.InvariantCulture) + " bytes)");
                sb.AppendLine("lang=" + Config.Current.Language);
            }
            catch (Exception ex)
            {
                sb.AppendLine("error=" + ex);
            }
            WriteLog(sb.ToString(), true);
        }

        private static void WriteLog(string text, bool alsoSelfTest = false)
        {
            try
            {
                string name = alsoSelfTest ? "selftest.txt" : "error.log";
                File.WriteAllText(Path.Combine(Config.Current.DataDir, name), text, new UTF8Encoding(false));
            }
            catch { }
        }

        private static bool HasArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }

    /// <summary>托盘与窗口图标：优先用 exe 内嵌图标，取不到就现画一个电池。</summary>
    internal static class TrayIconFactory
    {
        private static Icon _icon;

        public static Icon Create()
        {
            if (_icon != null) return _icon;
            try { _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            if (_icon == null)
            {
                Bitmap bmp = new Bitmap(32, 32);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush body = new SolidBrush(Color.FromArgb(0, 150, 136)))
                    using (SolidBrush cap = new SolidBrush(Color.FromArgb(0, 120, 110)))
                    {
                        g.FillRectangle(body, 3, 9, 21, 14);
                        g.FillRectangle(cap, 24, 13, 5, 6);
                        g.FillRectangle(Brushes.White, 5, 11, 6, 10);
                    }
                }
                _icon = Icon.FromHandle(bmp.GetHicon());
            }
            return _icon;
        }
    }
}
