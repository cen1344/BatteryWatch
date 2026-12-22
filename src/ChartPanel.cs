using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BatteryWatch
{
    /// <summary>双曲线图：上为最近 24 小时电量，下为最近 14 天满充容量。</summary>
    internal sealed class ChartPanel : Panel
    {
        public List<Sample> Data = new List<Sample>();

        public ChartPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int leftPad = 54, rightPad = 16, topPad = 28, gap = 44, bottomPad = 26;
            int avail = Height - topPad - gap - bottomPad;
            if (avail < 60) return;
            int h = avail / 2;
            Rectangle r1 = new Rectangle(leftPad, topPad, Width - leftPad - rightPad, h);
            Rectangle r2 = new Rectangle(leftPad, topPad + h + gap, Width - leftPad - rightPad, h);

            DrawPercent(g, r1);
            DrawCapacity(g, r2);
        }

        private void DrawTitle(Graphics g, string text, Rectangle r)
        {
            using (Font f = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 70, 70)))
                g.DrawString(text, f, b, r.Left, r.Top - 18);
        }

        private void DrawEmpty(Graphics g, Rectangle r)
        {
            using (Font f = new Font("Microsoft YaHei UI", 9f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(160, 160, 160)))
            {
                string t = Lang.T("chart.empty");
                SizeF sz = g.MeasureString(t, f);
                g.DrawString(t, f, b, r.Left + (r.Width - sz.Width) / 2, r.Top + (r.Height - sz.Height) / 2);
            }
        }

        private void GridLine(Graphics g, Rectangle r, float y, Color c)
        {
            using (Pen p = new Pen(c, 1))
                g.DrawLine(p, r.Left, y, r.Right, y);
        }

        /// <summary>按步长抽稀：像素级宽度最多 2 个点，绘制开销与数据量脱钩。</summary>
        private static List<PointF> Downsample(List<PointF> pts, int max)
        {
            int n = pts.Count;
            if (n <= max) return pts;
            int step = (int)Math.Ceiling(n / (double)max);
            List<PointF> o = new List<PointF>(max + 2);
            for (int i = 0; i < n; i += step) o.Add(pts[i]);
            if (o.Count == 0 || o[o.Count - 1] != pts[n - 1]) o.Add(pts[n - 1]);
            return o;
        }

        private void DrawPercent(Graphics g, Rectangle r)
        {
            DrawTitle(g, Lang.T("chart.percent"), r);
            using (Pen border = new Pen(Color.FromArgb(225, 228, 232)))
                g.DrawRectangle(border, r);

            for (int v = 0; v <= 100; v += 25)
            {
                float y = r.Bottom - r.Height * v / 100f;
                GridLine(g, r, y, v == 0 ? Color.FromArgb(200, 204, 209) : Color.FromArgb(238, 240, 243));
                using (Font f = new Font("Segoe UI", 7.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(130, 130, 130)))
                    g.DrawString(v.ToString(), f, b, 18, y - 7);
            }

            DateTime end = DateTime.Now;
            DateTime start = end.AddHours(-24);
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < Data.Count; i++)
            {
                Sample s = Data[i];
                if (s.Time < start || s.Time > end || s.Percent < 0) continue;
                float x = r.Left + (float)((s.Time - start).TotalMinutes / (24 * 60.0)) * r.Width;
                float y = r.Bottom - r.Height * s.Percent / 100f;
                pts.Add(new PointF(x, y));
            }

            if (pts.Count == 0) DrawEmpty(g, r);
            else if (pts.Count == 1)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(0, 150, 136)))
                    g.FillEllipse(b, pts[0].X - 2.5f, pts[0].Y - 2.5f, 5, 5);
            }
            else
            {
                pts = Downsample(pts, Math.Max(400, r.Width * 2));
                using (Pen p = new Pen(Color.FromArgb(0, 150, 136), 1.6f))
                    g.DrawLines(p, pts.ToArray());
            }

            using (Font f = new Font("Segoe UI", 7.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(130, 130, 130)))
            {
                g.DrawString(start.ToString("HH:mm"), f, b, r.Left, r.Bottom + 4);
                string mid = start.AddHours(12).ToString("HH:mm");
                SizeF ms = g.MeasureString(mid, f);
                g.DrawString(mid, f, b, r.Left + r.Width / 2f - ms.Width / 2, r.Bottom + 4);
                string nowTxt = end.ToString("HH:mm");
                SizeF ns = g.MeasureString(nowTxt, f);
                g.DrawString(nowTxt, f, b, r.Right - ns.Width, r.Bottom + 4);
            }
        }

        private void DrawCapacity(Graphics g, Rectangle r)
        {
            DrawTitle(g, Lang.T("chart.capacity"), r);
            using (Pen border = new Pen(Color.FromArgb(225, 228, 232)))
                g.DrawRectangle(border, r);

            DateTime end = DateTime.Now;
            DateTime start = end.AddDays(-14);
            List<Sample> pts = new List<Sample>();
            for (int i = 0; i < Data.Count; i++)
            {
                Sample s = Data[i];
                if (s.Time < start || s.Full <= 0) continue;
                pts.Add(s);
            }

            if (pts.Count == 0) { DrawEmpty(g, r); return; }

            double min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                double v = pts[i].Full / 1000.0;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            if (max - min < 2) { double m = (max + min) / 2; min = m - 1; max = m + 1; }
            else { double pad = (max - min) * 0.15; min -= pad; max += pad; }
            if (min < 0) min = 0;

            for (int i = 0; i <= 2; i++)
            {
                double v = min + (max - min) * i / 2.0;
                float y = r.Bottom - (float)((v - min) / (max - min)) * r.Height;
                GridLine(g, r, y, i == 0 ? Color.FromArgb(200, 204, 209) : Color.FromArgb(238, 240, 243));
                using (Font f = new Font("Segoe UI", 7.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(130, 130, 130)))
                    g.DrawString(v.ToString("0.0"), f, b, 16, y - 7);
            }

            List<PointF> line = new List<PointF>();
            for (int i = 0; i < pts.Count; i++)
            {
                float x = r.Left + (float)((pts[i].Time - start).TotalMinutes / (14 * 1440.0)) * r.Width;
                float y = r.Bottom - (float)((pts[i].Full / 1000.0 - min) / (max - min)) * r.Height;
                line.Add(new PointF(x, y));
            }
            if (line.Count == 1)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 126, 34)))
                    g.FillEllipse(b, line[0].X - 2.5f, line[0].Y - 2.5f, 5, 5);
            }
            else
            {
                line = Downsample(line, Math.Max(400, r.Width * 2));
                using (Pen p = new Pen(Color.FromArgb(230, 126, 34), 1.6f))
                    g.DrawLines(p, line.ToArray());
            }

            using (Font f = new Font("Segoe UI", 7.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(130, 130, 130)))
            {
                g.DrawString(start.ToString("MM-dd"), f, b, r.Left, r.Bottom + 4);
                string nowTxt = end.ToString("MM-dd");
                SizeF ns = g.MeasureString(nowTxt, f);
                g.DrawString(nowTxt, f, b, r.Right - ns.Width, r.Bottom + 4);
            }
        }
    }
}
