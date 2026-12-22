using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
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
                sb.AppendLine("temp_c=" + (s.HasTemp ? s.TempC.ToString("0.0", CultureInfo.InvariantCulture) : "n/a"));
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

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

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

        /// <summary>
        /// 按电量现画托盘图标：绿/橙/红表示电量高低，充电加闪电，异常在右上角加红色感叹号。
        /// 返回值由调用方持有并在替换时 Dispose（句柄已 DestroyIcon，不会泄漏 GDI）。
        /// </summary>
        public static Icon CreateBattery(int percent, bool charging, bool alert)
        {
            Size sz = SystemInformation.SmallIconSize;
            int w = sz.Width < 16 ? 16 : sz.Width;
            int h = sz.Height < 16 ? 16 : sz.Height;
            float s = w / 32f;

            using (Bitmap bmp = new Bitmap(w, h))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    Color c;
                    if (alert) c = Color.FromArgb(214, 48, 49);
                    else if (percent < 0) c = Color.FromArgb(145, 149, 155);
                    else if (percent <= 15) c = Color.FromArgb(214, 48, 49);
                    else if (percent <= 35) c = Color.FromArgb(230, 126, 34);
                    else c = Color.FromArgb(0, 150, 136);

                    using (SolidBrush body = new SolidBrush(c))
                    using (SolidBrush cap = new SolidBrush(Color.FromArgb(
                        Math.Max(0, c.R - 20), Math.Max(0, c.G - 20), Math.Max(0, c.B - 20))))
                    {
                        g.FillRectangle(body, 2 * s, 8 * s, 22 * s, 16 * s);
                        g.FillRectangle(cap, 24 * s, 12 * s, 5 * s, 8 * s);
                    }

                    int p = percent < 0 ? 0 : (percent > 100 ? 100 : percent);
                    float innerW = 18 * s * p / 100f;
                    if (innerW >= 0.5f)
                    {
                        using (SolidBrush fill = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                            g.FillRectangle(fill, 4 * s, 10 * s, innerW, 12 * s);
                    }

                    if (charging)
                    {
                        PointF[] bolt = new PointF[]
                        {
                            new PointF(17 * s, 3 * s), new PointF(8 * s, 18 * s), new PointF(15 * s, 18 * s),
                            new PointF(11 * s, 29 * s), new PointF(23 * s, 13 * s), new PointF(16 * s, 13 * s)
                        };
                        using (SolidBrush gold = new SolidBrush(Color.FromArgb(255, 205, 30)))
                            g.FillPolygon(gold, bolt);
                    }

                    if (alert)
                    {
                        float badge = 13 * s;
                        using (SolidBrush white = new SolidBrush(Color.White))
                            g.FillEllipse(white, w - badge, 0, badge, badge);
                        using (SolidBrush red = new SolidBrush(Color.FromArgb(214, 48, 49)))
                        using (Font f = new Font("Segoe UI", 8.5f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                        {
                            SizeF ts = g.MeasureString("!", f);
                            g.DrawString("!", f, red,
                                w - badge + (badge - ts.Width) / 2, (badge - ts.Height) / 2);
                        }
                    }
                }

                IntPtr handle = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }
}
