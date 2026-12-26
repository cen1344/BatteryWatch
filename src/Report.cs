using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;

namespace BatteryWatch
{
    /// <summary>把记录导出成一份自包含的 HTML 报告（纯 CSS + 内联 SVG，不依赖网络）。</summary>
    internal static class Report
    {
        public const string Version = "1.3.0";

        public static void Generate(string path)
        {
            Generate(path, DateTime.MinValue);
        }

        public static void Generate(string path, DateTime from)
        {
            List<Sample> all = Store.LoadSince(from, 500000);
            string html = Build(all, from);
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, html, new UTF8Encoding(true));
        }

        private static string Build(List<Sample> all, DateTime cutFrom)
        {
            StringBuilder b = new StringBuilder();
            b.Append("<!DOCTYPE html>\n<html lang=\"").Append(Lang.Current == 1 ? "en" : "zh-CN").Append("\">\n<head>\n");
            b.Append("<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
            b.Append("<title>").Append(Esc(Lang.T("report.title"))).Append("</title>\n");
            b.Append(Style());
            b.Append("</head>\n<body>\n<div class=\"wrap\">\n");

            Sample last = all.Count > 0 ? all[all.Count - 1] : null;
            Sample first = all.Count > 0 ? all[0] : null;
            int design = last != null && last.Design > 0 ? last.Design : Config.Current.DesignCapacity;

            b.Append("<h1>").Append(Esc(Lang.T("report.title"))).Append("</h1>\n<div class=\"sub\">");
            b.Append(Esc(Lang.T("report.generated"))).Append(": ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            b.Append(" &nbsp;·&nbsp; ").Append(Esc(Lang.T("report.computer"))).Append(": ").Append(Esc(Environment.MachineName));
            b.Append(" &nbsp;·&nbsp; ").Append(Esc(Lang.T("report.model"))).Append(": ").Append(Esc(MachineModel()));
            b.Append(" &nbsp;·&nbsp; ").Append(Esc(Lang.T("report.os"))).Append(": ").Append(Esc(OsName()));
            b.Append("</div>\n");

            if (all.Count == 0)
            {
                b.Append("<div class=\"card\"><p>").Append(Esc(Lang.T("msg.noData"))).Append("</p></div>\n</div>\n</body>\n</html>");
                return b.ToString();
            }

            // 健康度用近 24h 满充容量的中位数，避免单次 WMI 抖动把结论带偏；样本不足才用最后一点
            double healthFcc = 0;
            List<double> fccDay = new List<double>();
            DateTime healthFrom = last.Time.AddHours(-24);
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Time >= healthFrom && all[i].Full > 0)
                    fccDay.Add(all[i].Full);
            }
            if (fccDay.Count >= 5)
            {
                fccDay.Sort();
                int n = fccDay.Count;
                healthFcc = n % 2 == 1 ? fccDay[n / 2] : (fccDay[n / 2 - 1] + fccDay[n / 2]) / 2.0;
            }
            else if (last.Full > 0)
            {
                healthFcc = last.Full;
            }
            double health = healthFcc > 0 ? healthFcc * 100.0 / design : 0;
            double days = Math.Max(0, (last.Time - first.Time).TotalDays);

            // ---------- 概要 ----------
            b.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.summary"))).Append("</h2><div class=\"kv\">");
            b.Append(Cell(Lang.T("report.health"), F0(health) + "%"));
            b.Append(Cell(Lang.T("report.fcc"), F1(last.Full / 1000.0) + " Wh"));
            b.Append(Cell(Lang.T("report.design"), F1(design / 1000.0) + " Wh"));
            b.Append(Cell(Lang.T("report.samples"), all.Count.ToString(CultureInfo.InvariantCulture)));
            b.Append(Cell(Lang.T("report.days"), days >= 1
                ? F1(days) + " " + Lang.T("report.unit.day")
                : F1(days * 24) + " " + Lang.T("report.unit.hour")));
            b.Append(Cell(Lang.T("report.interval"), Config.Current.IntervalSeconds.ToString(CultureInfo.InvariantCulture) + " s"));
            b.Append("</div>");
            b.Append("<div class=\"sub\" style=\"margin-top:10px\">").Append(Esc(Lang.T("report.period"))).Append(": ")
                .Append(first.Time.ToString("yyyy-MM-dd HH:mm")).Append(" → ").Append(last.Time.ToString("yyyy-MM-dd HH:mm")).Append("</div>");
            if (cutFrom != DateTime.MinValue)
                b.Append("<div class=\"sub\">").Append(Esc(Lang.F("report.rangeNote", cutFrom.ToString("yyyy-MM-dd HH:mm")))).Append("</div>");
            b.Append("</div>\n");

            // ---------- 电池参数 ----------
            int minFcc = int.MaxValue, maxFcc = 0, minV = int.MaxValue, maxV = 0;
            double minT = double.MaxValue, maxT = double.MinValue, sumT = 0;
            int nT = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Full > 0)
                {
                    if (all[i].Full < minFcc) minFcc = all[i].Full;
                    if (all[i].Full > maxFcc) maxFcc = all[i].Full;
                }
                if (all[i].Voltage > 0)
                {
                    if (all[i].Voltage < minV) minV = all[i].Voltage;
                    if (all[i].Voltage > maxV) maxV = all[i].Voltage;
                }
                if (all[i].HasTemp)
                {
                    nT++;
                    sumT += all[i].TempC;
                    if (all[i].TempC < minT) minT = all[i].TempC;
                    if (all[i].TempC > maxT) maxT = all[i].TempC;
                }
            }

            b.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.params"))).Append("</h2><table>");
            b.Append(Row(Lang.T("report.name"), BatteryField("DeviceName")));
            b.Append(Row(Lang.T("report.vendor"), BatteryField("ManufactureName")));
            b.Append(Row(Lang.T("report.design"), F1(design / 1000.0) + " Wh (" + design.ToString(CultureInfo.InvariantCulture) + " mWh)"));
            b.Append(Row(Lang.T("report.fcc"), F1(last.Full / 1000.0) + " Wh (" + last.Full.ToString(CultureInfo.InvariantCulture) + " mWh)"));
            b.Append(Row(Lang.T("report.health"), F0(health) + "%"));
            b.Append(Row(Lang.T("report.fccMax"), maxFcc > 0 ? F1(maxFcc / 1000.0) + " Wh" : "-"));
            b.Append(Row(Lang.T("report.fccMin"), minFcc != int.MaxValue ? F1(minFcc / 1000.0) + " Wh" : "-"));
            b.Append(Row(Lang.T("report.volt"), minV != int.MaxValue ? F2(minV / 1000.0) + " – " + F2(maxV / 1000.0) + " V" : "-"));
            b.Append(Row(Lang.T("report.temp"), nT > 0 ? F1(minT) + " – " + F1(maxT) + " ℃" : Lang.T("report.na")));
            b.Append(Row(Lang.T("report.tempAvg"), nT > 0 ? F1(sumT / nT) + " ℃" : Lang.T("report.na")));
            b.Append(Row(Lang.T("report.cycles"), Lang.T("report.na")));
            b.Append("</table></div>\n");

            // ---------- 每日满充容量 ----------
            b.Append(DailyCard(all));

            // ---------- 使用统计 ----------
            double chargeHours = 0, disHours = 0, chargeWh = 0, disWh = 0;
            double chargeSec = 0, disSec = 0;
            for (int i = 1; i < all.Count; i++)
            {
                double dt = (all[i].Time - all[i - 1].Time).TotalSeconds;
                if (dt <= 0) continue;
                double cap = Math.Min(dt, Math.Max(30, Config.Current.IntervalSeconds * 3));
                Sample prev = all[i - 1];
                if (prev.Charging) { chargeSec += cap; chargeWh += prev.Rate > 0 ? prev.Rate / 1000.0 * cap / 3600.0 : 0; }
                else if (prev.Rate < 0) { disSec += cap; disWh += -prev.Rate / 1000.0 * cap / 3600.0; }
            }
            chargeHours = chargeSec / 3600.0;
            disHours = disSec / 3600.0;
            double avgChargeW = chargeHours > 0.01 ? chargeWh / chargeHours : 0;
            double avgDisW = disHours > 0.01 ? disWh / disHours : 0;
            double runtimeH = avgDisW > 0.1 ? (last.Full / 1000.0) / avgDisW : 0;

            b.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.stats"))).Append("</h2><table>");
            b.Append(Row(Lang.T("report.chargeTime"), Dur(chargeHours)));
            b.Append(Row(Lang.T("report.disTime"), Dur(disHours)));
            b.Append(Row(Lang.T("report.avgCharge"), avgChargeW > 0 ? F1(avgChargeW) + " W" : "-"));
            b.Append(Row(Lang.T("report.avgDis"), avgDisW > 0 ? F1(avgDisW) + " W" : "-"));
            b.Append(Row(Lang.T("report.runtime"), runtimeH > 0 ? Dur(runtimeH) : "-"));
            b.Append("</table></div>\n");

            // ---------- 分析结论 ----------
            b.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.analysis"))).Append("</h2><ul>");
            foreach (string line in Analyse(all, last, design, health, avgDisW))
                b.Append("<li>").Append(Esc(line)).Append("</li>");
            b.Append("</ul></div>\n");

            // ---------- 趋势图 ----------
            b.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.charts"))).Append("</h2>");
            b.Append("<div class=\"chartTitle\">").Append(Esc(Lang.T("report.fccChart"))).Append("</div>");
            b.Append(Svg(all, false, 920, 240));
            b.Append("<div class=\"chartTitle\" style=\"margin-top:18px\">").Append(Esc(Lang.T("report.pctChart"))).Append("</div>");
            List<Sample> recent = new List<Sample>();
            DateTime from = last.Time.AddHours(-48);
            for (int i = 0; i < all.Count; i++) if (all[i].Time >= from) recent.Add(all[i]);
            b.Append(Svg(recent, true, 920, 220));
            b.Append("</div>\n");

            b.Append("<div class=\"foot\">").Append(Esc(Lang.F("report.footer", Version, Config.CsvPath))).Append("</div>\n");
            b.Append("</div>\n</body>\n</html>");
            return b.ToString();
        }

        // ---------------- 分析 ----------------

        private static List<string> Analyse(List<Sample> all, Sample last, int design, double health, double avgDisW)
        {
            List<string> list = new List<string>();

            if (health >= 80) list.Add(Lang.F("analysis.health.good", health));
            else if (health >= 60) list.Add(Lang.F("analysis.health.fair", health));
            else if (health >= 40) list.Add(Lang.F("analysis.health.poor", health));
            else if (health > 0) list.Add(Lang.F("analysis.health.bad", health));

            // 满充容量长期等于设计容量 → 电量计未学习 / 克隆 BMS
            int withFull = 0, equalsDesign = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Full <= 0) continue;
                withFull++;
                if (Math.Abs(all[i].Full - design) <= design * 0.01) equalsDesign++;
            }
            if (withFull > 0 && equalsDesign * 1.0 / withFull >= 0.8)
                list.Add(Lang.F("analysis.gauge", design / 1000.0));

            // 电量跳变
            int jumps = 0, worstFrom = 0, worstTo = 0;
            for (int i = 1; i < all.Count; i++)
            {
                if (all[i].Percent < 0 || all[i - 1].Percent < 0) continue;
                if ((all[i].Time - all[i - 1].Time).TotalSeconds > 900) continue;
                int d = all[i].Percent - all[i - 1].Percent;
                if (Math.Abs(d) < 5) continue;
                jumps++;
                if (Math.Abs(d) > Math.Abs(worstTo - worstFrom))
                {
                    worstFrom = all[i - 1].Percent;
                    worstTo = all[i].Percent;
                }
            }
            if (jumps > 0) list.Add(Lang.F("analysis.jumps", jumps, worstFrom, worstTo));

            // 24 小时内满充容量异常下降：单调队列维护滚动窗口最大值，O(n) 完成
            double worstDrop = 0;
            LinkedList<KeyValuePair<DateTime, int>> deque = new LinkedList<KeyValuePair<DateTime, int>>();
            for (int i = 0; i < all.Count; i++)
            {
                Sample cur = all[i];
                if (cur.Full <= 0) continue;

                while (deque.Count > 0 && (cur.Time - deque.First.Value.Key).TotalHours > 24)
                    deque.RemoveFirst();

                if (deque.Count > 0)
                {
                    double drop = (deque.First.Value.Value - cur.Full) / 1000.0;
                    if (drop > worstDrop) worstDrop = drop;
                }

                while (deque.Count > 0 && deque.Last.Value.Value <= cur.Full)
                    deque.RemoveLast();
                deque.AddLast(new KeyValuePair<DateTime, int>(cur.Time, cur.Full));
            }
            if (worstDrop > design * 0.05 / 1000.0)
                list.Add(Lang.F("analysis.drop", worstDrop));

            // 温度
            double minT = double.MaxValue, maxT = double.MinValue;
            int nT = 0;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].HasTemp) continue;
                nT++;
                if (all[i].TempC < minT) minT = all[i].TempC;
                if (all[i].TempC > maxT) maxT = all[i].TempC;
            }
            if (nT == 0) list.Add(Lang.T("analysis.temp.none"));
            else if (maxT >= 45) list.Add(Lang.F("analysis.temp.high", maxT));
            else if (nT >= 3) list.Add(Lang.F("analysis.temp.ok", minT, maxT));

            if (list.Count == 0) list.Add(Lang.T("analysis.none"));
            return list;
        }

        // ---------------- 每日满充容量 ----------------

        private static string DailyCard(List<Sample> all)
        {
            SortedDictionary<string, double[]> d = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
            for (int i = 0; i < all.Count; i++)
            {
                Sample s = all[i];
                if (s.Full <= 0) continue;
                string key = s.Time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                double[] a;
                if (!d.TryGetValue(key, out a))
                {
                    a = new double[] { 0, 0, double.MaxValue };
                    d[key] = a;
                }
                double wh = s.Full / 1000.0;
                a[0]++;
                a[1] += wh;
                if (wh < a[2]) a[2] = wh;
            }
            if (d.Count == 0) return "";

            StringBuilder sb = new StringBuilder();
            sb.Append("<div class=\"card\"><h2>").Append(Esc(Lang.T("report.daily"))).Append("</h2><table class=\"daily\">");
            sb.Append("<tr><td>").Append(Esc(Lang.T("report.dailyDate"))).Append("</td><td><b>")
              .Append(Esc(Lang.T("report.dailyAvg"))).Append("</b></td><td><b>")
              .Append(Esc(Lang.T("report.dailyMin"))).Append("</b></td><td><b>")
              .Append(Esc(Lang.T("report.dailyN"))).Append("</b></td></tr>");
            foreach (KeyValuePair<string, double[]> kv in d)
            {
                double[] a = kv.Value;
                sb.Append("<tr><td>").Append(kv.Key).Append("</td><td>")
                  .Append(F1(a[1] / a[0])).Append("</td><td>").Append(F1(a[2])).Append("</td><td>")
                  .Append(((int)a[0]).ToString(CultureInfo.InvariantCulture)).Append("</td></tr>");
            }
            sb.Append("</table></div>\n");
            return sb.ToString();
        }

        // ---------------- SVG 折线 ----------------

        private static string Svg(List<Sample> pts, bool percentMode, int w, int h)
        {
            int left = 48, right = 12, top = 12, bottom = 24;
            int iw = w - left - right, ih = h - top - bottom;

            List<Sample> use = new List<Sample>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (percentMode ? pts[i].Percent >= 0 : pts[i].Full > 0) use.Add(pts[i]);
            }
            if (use.Count == 0)
                return "<svg viewBox=\"0 0 " + w + " " + h + "\" width=\"100%\" height=\"" + h + "\"><text x=\"12\" y=\"" + (h / 2) +
                       "\" fill=\"#999\" font-size=\"13\">" + Esc(Lang.T("chart.empty")) + "</text></svg>";

            // 降采样，最多 600 点
            int step = Math.Max(1, use.Count / 600);
            List<Sample> plot = new List<Sample>();
            for (int i = 0; i < use.Count; i += step) plot.Add(use[i]);
            if (plot[plot.Count - 1] != use[use.Count - 1]) plot.Add(use[use.Count - 1]);

            double min, max;
            if (percentMode) { min = 0; max = 100; }
            else
            {
                min = double.MaxValue; max = double.MinValue;
                for (int i = 0; i < plot.Count; i++)
                {
                    double v = plot[i].Full / 1000.0;
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
                if (max - min < 1) { double m = (max + min) / 2; min = m - 0.5; max = m + 0.5; }
                else { double pad = (max - min) * 0.15; min -= pad; max += pad; }
                if (min < 0) min = 0;
            }

            DateTime t0 = plot[0].Time, t1 = plot[plot.Count - 1].Time;
            double span = Math.Max(1, (t1 - t0).TotalSeconds);

            StringBuilder sb = new StringBuilder();
            sb.Append("<svg viewBox=\"0 0 ").Append(w).Append(' ').Append(h)
              .Append("\" width=\"100%\" height=\"").Append(h).Append("\" font-family=\"Segoe UI, Microsoft YaHei, sans-serif\">");
            sb.Append("<rect x=\"").Append(left).Append("\" y=\"").Append(top).Append("\" width=\"").Append(iw)
              .Append("\" height=\"").Append(ih).Append("\" fill=\"#fbfcfd\" stroke=\"#e6e8eb\"/>");

            // 网格与 Y 轴标签
            int lines = percentMode ? 4 : 4;
            for (int i = 0; i <= lines; i++)
            {
                double v = min + (max - min) * i / lines;
                double y = top + ih - ih * (v - min) / (max - min);
                sb.Append("<line x1=\"").Append(left).Append("\" y1=\"").Append(F1(y))
                  .Append("\" x2=\"").Append(left + iw).Append("\" y2=\"").Append(F1(y))
                  .Append("\" stroke=\"").Append(i == 0 ? "#dfe3e7" : "#eef0f2").Append("\"/>");
                string label = percentMode ? F0(v) : F1(v);
                sb.Append("<text x=\"").Append(left - 6).Append("\" y=\"").Append(F1(y + 3.5))
                  .Append("\" text-anchor=\"end\" font-size=\"10\" fill=\"#8a9099\">").Append(label).Append("</text>");
            }

            // 折线
            StringBuilder path = new StringBuilder();
            for (int i = 0; i < plot.Count; i++)
            {
                double v = percentMode ? plot[i].Percent : plot[i].Full / 1000.0;
                double x = left + iw * (plot[i].Time - t0).TotalSeconds / span;
                double y = top + ih - ih * (v - min) / (max - min);
                if (path.Length > 0) path.Append(' ');
                path.Append(F1(x)).Append(',').Append(F1(y));
            }
            sb.Append("<polyline fill=\"none\" stroke=\"").Append(percentMode ? "#009688" : "#e67e22")
              .Append("\" stroke-width=\"1.6\" stroke-linejoin=\"round\" points=\"").Append(path).Append("\"/>");

            // X 轴标签
            sb.Append("<text x=\"").Append(left).Append("\" y=\"").Append(h - 6)
              .Append("\" font-size=\"10\" fill=\"#8a9099\">").Append(t0.ToString("MM-dd HH:mm")).Append("</text>");
            sb.Append("<text x=\"").Append(left + iw).Append("\" y=\"").Append(h - 6)
              .Append("\" text-anchor=\"end\" font-size=\"10\" fill=\"#8a9099\">").Append(t1.ToString("MM-dd HH:mm")).Append("</text>");

            sb.Append("</svg>");
            return sb.ToString();
        }

        // ---------------- 小工具 ----------------

        private static string Cell(string k, string v)
        {
            return "<div><span>" + Esc(k) + "</span><b>" + Esc(v) + "</b></div>";
        }

        private static string Row(string k, string v)
        {
            return "<tr><td class=\"k\">" + Esc(k) + "</td><td>" + Esc(v) + "</td></tr>";
        }

        private static string Dur(double hours)
        {
            int mins = (int)Math.Round(hours * 60);
            if (mins < 60) return mins.ToString(CultureInfo.InvariantCulture) + " min";
            return (mins / 60).ToString(CultureInfo.InvariantCulture) + " h " + (mins % 60).ToString("00") + " min";
        }

        private static string F0(double v) { return v.ToString("0", CultureInfo.InvariantCulture); }
        private static string F1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        private static string F2(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        private static string Esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string MachineModel()
        {
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT Manufacturer,Model FROM Win32_ComputerSystem");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo)
                        {
                            string s = (Str(mo["Manufacturer"]) + " " + Str(mo["Model"])).Trim();
                            if (s.Length > 0) return s;
                        }
                    }
                }
            }
            catch { }
            return Environment.MachineName;
        }

        private static string BatteryField(string name)
        {
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "root\\wmi", "SELECT " + name + " FROM BatteryStaticData");
                using (se)
                using (ManagementObjectCollection col = se.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        using (mo)
                        {
                            string v = Str(mo[name]);
                            if (v.Length > 0) return v;
                        }
                    }
                }
            }
            catch { }
            return Lang.T("report.na");
        }

        private static string Str(object o) { return o == null ? "" : o.ToString().Trim(); }

        /// <summary>Environment.OSVersion 在未声明兼容性的 exe 里会返回 6.2，这里直接读注册表拿真实名称。</summary>
        private static string OsName()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string name = Str(k.GetValue("ProductName"));
                        string ver = Str(k.GetValue("DisplayVersion"));
                        string build = Str(k.GetValue("CurrentBuild"));
                        string s = name;
                        if (ver.Length > 0) s += " " + ver;
                        if (build.Length > 0) s += " (build " + build + ")";
                        if (s.Length > 0) return s;
                    }
                }
            }
            catch { }
            return Environment.OSVersion.VersionString;
        }

        private static string Style()
        {
            return
                "<style>\n" +
                "*{box-sizing:border-box}\n" +
                "body{margin:0;background:#f5f6f8;color:#222;font-family:'Segoe UI','Microsoft YaHei',sans-serif;font-size:14px}\n" +
                ".wrap{max-width:980px;margin:0 auto;padding:26px 18px 34px}\n" +
                "h1{font-size:22px;margin:0 0 6px;font-weight:600}\n" +
                ".sub{color:#7a8089;font-size:12.5px;line-height:1.7}\n" +
                ".card{background:#fff;border:1px solid #e6e8eb;border-radius:10px;padding:16px 18px;margin:14px 0}\n" +
                ".card h2{font-size:14px;margin:0 0 12px;color:#0a7c6e;font-weight:600}\n" +
                ".kv{display:flex;flex-wrap:wrap;gap:10px}\n" +
                ".kv div{flex:1 1 130px;background:#fafbfc;border:1px solid #eef0f2;border-radius:8px;padding:9px 11px}\n" +
                ".kv span{display:block;color:#8a9099;font-size:11.5px}\n" +
                ".kv b{display:block;font-size:18px;margin-top:3px;font-weight:600}\n" +
                "table{width:100%;border-collapse:collapse;font-size:13px}\n" +
                "td{padding:7px 4px;border-bottom:1px solid #f2f3f5}\n" +
                "td.k{color:#7a8089;width:38%}\n" +
                "table.daily td:first-child{color:#7a8089;width:30%}\n" +
                "tr:last-child td{border-bottom:none}\n" +
                "ul{margin:4px 0 0 18px;padding:0;line-height:1.9;font-size:13px}\n" +
                ".chartTitle{font-size:12.5px;color:#5a6068;margin-bottom:6px}\n" +
                ".foot{color:#a0a5ad;font-size:11.5px;text-align:center;margin-top:20px}\n" +
                "@media print{body{background:#fff}.card{break-inside:avoid}}\n" +
                "</style>\n";
        }
    }
}
