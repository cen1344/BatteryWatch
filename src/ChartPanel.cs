using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

namespace BatteryWatch
{
    /// <summary>
    /// 单条交互式趋势图：指标可切换、滚轮缩放、左键拖动平移、双击重置、
    /// 鼠标移动显示十字线与该点数值，右键可另存 PNG / 复制。
    /// 没有任何后台定时器：只在换数据、缩放拖动和鼠标移动时重绘。
    /// </summary>
    internal sealed class ChartPanel : Control
    {
        private List<Sample> _data = new List<Sample>();
        private int _metric;
        private double _rangeHours = 24;

        // 可见时间窗（DateTime.Ticks 的 double 形式）；_following=true 时跟随最新数据
        private bool _following = true;
        private double _t0, _t1;
        private double _dataMin, _dataMax;
        private double _navMin, _navMax;

        private Rectangle _plot;
        private double _yMin, _yMax;

        // 底部横向滚动条（放大后翻看历史）
        private HScrollBar _scroll;
        private bool _syncScroll;
        private bool _exporting;

        // 十字光标
        private int _hoverIndex = -1;
        private int _mouseX, _mouseY;

        // 拖动平移
        private bool _dragging;
        private int _dragX;
        private double _dragT0, _dragT1;

        // MATLAB 风格工具：0=平移 1=框选缩放 2=数据光标
        private int _mode;
        private bool _boxZooming;
        private Point _boxStart;
        private Rectangle _boxRect;
        private ToolStripMenuItem _miLockPct;

        /// <summary>电量图是否固定 0–100%；其余指标始终自动收紧。</summary>
        public bool PercentFixed = Config.Current.PctFixed;

        private readonly Font _axisFont = new Font("Segoe UI", 7.5f);
        private readonly Font _axisTitleFont = new Font("Microsoft YaHei UI", 8f);
        private readonly Font _tipFont = new Font("Microsoft YaHei UI", 8.5f);
        private readonly Font _emptyFont = new Font("Microsoft YaHei UI", 9f);

        private static readonly Pen BorderPen = new Pen(Color.FromArgb(225, 228, 232));
        private static readonly Pen GridPen = new Pen(Color.FromArgb(238, 240, 243));
        private static readonly Pen AxisPen = new Pen(Color.FromArgb(190, 195, 201));
        private static readonly Pen ZeroPen = new Pen(Color.FromArgb(190, 194, 200));
        private static readonly Brush TextBrush = new SolidBrush(Color.FromArgb(120, 126, 134));
        private static readonly Brush MutedBrush = new SolidBrush(Color.FromArgb(160, 164, 170));

        private ContextMenuStrip _menu;
        private ToolStripMenuItem _miReset, _miSave, _miCopy;

        public ChartPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            _scroll = new HScrollBar();
            _scroll.Visible = false;
            _scroll.TabStop = false;
            _scroll.Scroll += ScrollBarScrolled;
            Controls.Add(_scroll);

            BuildMenu();
        }

        // ---------------- 对外接口 ----------------

        public void SetData(List<Sample> data, int metric, double rangeHours)
        {
            _data = data ?? new List<Sample>();
            _metric = metric;
            _rangeHours = rangeHours;
            if (_following) RecomputeWindow();
            else ClampWindow();
            UpdateScroll();
            UpdateLockMenu();
            Invalidate();
        }

        public void SetToolMode(int mode)
        {
            _mode = mode;
            _boxZooming = false;
            _boxRect = Rectangle.Empty;
            UpdateCursor();
            Invalidate();
        }

        public void ZoomCenter(double factor)
        {
            if (_data.Count == 0 || _t1 <= _t0) return;
            double center = (_t0 + _t1) / 2.0;
            ZoomAt(center, factor);
        }

        public void ResetView()
        {
            _following = true;
            _hoverIndex = -1;
            RecomputeWindow();
            UpdateScroll();
            Invalidate();
        }

        public void RefreshTexts()
        {
            if (_miReset != null) _miReset.Text = Lang.T("chart.reset");
            if (_miSave != null) _miSave.Text = Lang.T("chart.savePng");
            if (_miCopy != null) _miCopy.Text = Lang.T("chart.copy");
            if (_miLockPct != null) _miLockPct.Text = Lang.T("chart.lockPct");
            UpdateLockMenu();
            Invalidate();
        }

        // ---------------- 数值映射 ----------------

        private bool TryValue(Sample s, out double v)
        {
            v = 0;
            switch (_metric)
            {
                case 0:
                    if (s.Percent < 0) return false;
                    v = s.Percent; return true;
                case 1:
                    v = s.Rate / 1000.0; return true;
                case 2:
                    if (s.Voltage <= 0) return false;
                    v = s.Voltage / 1000.0; return true;
                case 3:
                    if (s.Full <= 0) return false;
                    v = s.Full / 1000.0; return true;
                case 4:
                    if (s.Remaining <= 0) return false;
                    v = s.Remaining / 1000.0; return true;
                case 5:
                    if (!s.HasTemp) return false;
                    v = s.TempC; return true;
            }
            return false;
        }

        private Color LineColor()
        {
            switch (_metric)
            {
                case 1: return Color.FromArgb(124, 92, 191);
                case 2: return Color.FromArgb(47, 111, 180);
                case 3: return Color.FromArgb(230, 126, 34);
                case 4: return Color.FromArgb(76, 150, 90);
                case 5: return Color.FromArgb(214, 88, 88);
                default: return Color.FromArgb(0, 150, 136);
            }
        }

        private string FormatY(double v)
        {
            switch (_metric)
            {
                case 0: return v.ToString("0", CultureInfo.InvariantCulture);
                case 2: return v.ToString("0.00", CultureInfo.InvariantCulture);
                default: return v.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private string FormatTip(Sample s)
        {
            double v;
            if (!TryValue(s, out v)) return "";
            string num;
            switch (_metric)
            {
                case 0: num = s.Percent + "%"; break;
                case 1: num = (s.Rate / 1000.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " W"; break;
                case 2: num = (s.Voltage / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " V"; break;
                case 3: num = (s.Full / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " Wh"; break;
                case 4: num = (s.Remaining / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " Wh"; break;
                case 5: num = s.TempC.ToString("0.0", CultureInfo.InvariantCulture) + " ℃"; break;
                default: num = FormatY(v); break;
            }
            if (_metric == 0)
                return num + "  " + Store.StateText(s);
            return num;
        }

        // ---------------- 时间窗 ----------------

        /// <summary>
        /// 取当前“范围下拉”加载深度内、且对当前指标有效的数据时间范围。
        /// 范围只决定加载/筛选深度；横轴默认 tight 到这些点的最小/最大时间。
        /// </summary>
        private bool ValidTimeRange(double depthTicks, out double min, out double max)
        {
            min = 0;
            max = 0;
            if (_data.Count == 0) return false;

            double latest = double.MinValue;
            for (int i = 0; i < _data.Count; i++)
            {
                double v;
                if (!TryValue(_data[i], out v)) continue;
                double tt = _data[i].Time.Ticks;
                if (tt > latest) latest = tt;
            }
            if (latest == double.MinValue) return false;

            double cutoff = depthTicks > 0 ? latest - depthTicks : double.MinValue;
            bool any = false;
            for (int i = 0; i < _data.Count; i++)
            {
                double v;
                if (!TryValue(_data[i], out v)) continue;
                double tt = _data[i].Time.Ticks;
                if (tt < cutoff) continue;
                if (!any || tt < min) min = tt;
                if (!any || tt > max) max = tt;
                any = true;
            }
            return any;
        }

        private double DepthTicks()
        {
            return _rangeHours > 0 ? TimeSpan.FromHours(_rangeHours).Ticks : 0;
        }

        private void ComputeNavBounds()
        {
            double min, max;
            if (!ValidTimeRange(DepthTicks(), out min, out max))
            {
                _navMin = _navMax = _dataMin = _dataMax = 0;
                return;
            }

            _dataMin = min;
            _dataMax = max;
            double span = Math.Max(TimeSpan.FromMinutes(1).Ticks, max - min);
            double pad = Math.Max(TimeSpan.FromSeconds(30).Ticks, span * 0.03);
            _navMin = min - pad;
            _navMax = max + pad;
        }

        private void RecomputeWindow()
        {
            ComputeNavBounds();
            if (_navMax <= _navMin)
            {
                double now = DateTime.Now.Ticks;
                double h = _rangeHours < 0 ? 24 : _rangeHours;
                _t1 = now;
                _t0 = now - TimeSpan.FromHours(h).Ticks;
                _navMin = _t0;
                _navMax = _t1;
                return;
            }

            _t0 = _navMin;
            _t1 = _navMax;
        }

        private void ClampWindow()
        {
            ComputeNavBounds();
            if (_navMax <= _navMin) return;

            double navSpan = _navMax - _navMin;
            double minSpan = TimeSpan.FromSeconds(60).Ticks;
            double span = _t1 - _t0;
            if (span < minSpan) span = minSpan;
            if (span >= navSpan)
            {
                _t0 = _navMin;
                _t1 = _navMax;
                return;
            }

            if (_t0 < _navMin) _t0 = _navMin;
            if (_t1 > _navMax)
            {
                _t1 = _navMax;
                _t0 = _t1 - span;
            }
            if (_t0 < _navMin) _t0 = _navMin;
            _t1 = _t0 + span;
        }

        /// <summary>拖动/滚动到最右侧时恢复“跟随最新数据”，查看历史时保持位置。</summary>
        private void UpdateFollowing()
        {
            if (_dataMax <= _dataMin) { _following = true; return; }
            double threshold = Math.Max(TimeSpan.FromMinutes(1).Ticks, (_t1 - _t0) * 0.02);
            _following = _t1 >= _navMax - threshold;
        }

        private double XToTime(float x)
        {
            return _t0 + (x - _plot.Left) / (double)_plot.Width * (_t1 - _t0);
        }

        private void ZoomAt(double anchor, double factor)
        {
            if (_data.Count == 0 || _t1 <= _t0) return;
            double oldSpan = _t1 - _t0;
            double newSpan = Math.Max(TimeSpan.FromSeconds(60).Ticks, oldSpan * factor);
            double ratio = (anchor - _t0) / oldSpan;
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            _t0 = anchor - newSpan * ratio;
            _t1 = _t0 + newSpan;
            _following = false;
            ClampWindow();
            UpdateScroll();
            Invalidate();
        }

        // ---------------- 横向滚动条 ----------------

        private void ScrollBarScrolled(object sender, ScrollEventArgs e)
        {
            if (_syncScroll) return;
            ComputeNavBounds();
            if (_navMax <= _navMin) return;

            double nav = _navMax - _navMin;
            double win = Math.Min(_t1 - _t0, nav);
            double movable = Math.Max(1, nav - win);
            double frac = e.NewValue / 10000.0;

            _t0 = _navMin + frac * movable;
            _t1 = _t0 + win;
            UpdateFollowing();
            Invalidate();
        }

        private void UpdateScroll()
        {
            if (_scroll == null) return;

            ComputeNavBounds();
            double nav = _navMax - _navMin;
            double win = _t1 - _t0;

            if (_data.Count < 2 || nav <= 0 || win <= 0 || win >= nav * 0.999 || _exporting)
            {
                _scroll.Visible = false;
                return;
            }

            _scroll.Visible = true;
            int large = Math.Max(1, (int)Math.Round(10000.0 * win / nav));
            _syncScroll = true;
            _scroll.LargeChange = large;
            _scroll.SmallChange = Math.Max(1, large / 20);
            _scroll.Maximum = 10000 + large - 1;

            double movable = Math.Max(1, nav - win);
            double frac = (_t0 - _navMin) / movable;
            if (frac < 0) frac = 0;
            if (frac > 1) frac = 1;
            _scroll.Value = (int)Math.Round(frac * 10000.0);
            _syncScroll = false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionScroll();
            UpdateScroll();
        }

        private void PositionScroll()
        {
            if (_scroll == null || !_scroll.Visible || _plot.Width <= 0) return;
            int y = XTitleY() + _axisTitleFont.Height + 4;
            _scroll.SetBounds(_plot.Left, y, _plot.Width, 14);
        }

        // ---------------- 绘制 ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            bool hasScroll = _scroll != null && _scroll.Visible && !_exporting;
            double span = _t1 - _t0;

            if (span <= 0 || _data.Count == 0)
            {
                _plot = ComputePlotRect(g, EstimateYLabelWidth(), hasScroll);
                if (_plot.Width < 40 || _plot.Height < 40) return;
                g.DrawRectangle(BorderPen, _plot);
                DrawAxisTitles(g);
                DrawEmpty(g, NoDataText());
                PositionScroll();
                return;
            }

            // 收集窗口内有效点
            double yMin = double.MaxValue, yMax = double.MinValue;
            int valid = 0;
            for (int i = 0; i < _data.Count; i++)
            {
                Sample s = _data[i];
                double v;
                if (!TryValue(s, out v)) continue;
                double tt = s.Time.Ticks;
                if (tt < _t0 || tt > _t1) continue;
                if (v < yMin) yMin = v;
                if (v > yMax) yMax = v;
                valid++;
            }

            if (valid == 0)
            {
                _plot = ComputePlotRect(g, EstimateYLabelWidth(), hasScroll);
                if (_plot.Width < 40 || _plot.Height < 40) return;
                g.DrawRectangle(BorderPen, _plot);
                DrawAxisTitles(g);
                DrawEmpty(g, NoDataText());
                PositionScroll();
                return;
            }

            ComputeYRange(yMin, yMax, valid);
            int yLabelWidth = MeasureYLabelWidth(g);
            _plot = ComputePlotRect(g, yLabelWidth, hasScroll);
            if (_plot.Width < 40 || _plot.Height < 40) return;

            List<PointF> pts = new List<PointF>();
            g.DrawRectangle(BorderPen, _plot);
            DrawAxisTitles(g);
            DrawYGrid(g);
            DrawXAxis(g);

            for (int i = 0; i < _data.Count; i++)
            {
                Sample s = _data[i];
                double v;
                if (!TryValue(s, out v)) continue;
                double tt = s.Time.Ticks;
                if (tt < _t0 || tt > _t1) continue;
                float x = XOf(tt);
                float y = YOf(v);
                pts.Add(new PointF(x, y));
            }

            Color color = LineColor();

            // 线下淡填充
            if (pts.Count >= 2)
            {
                List<PointF> fill = Downsample(pts, Math.Max(400, _plot.Width * 2));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddLines(fill.ToArray());
                    path.AddLine(fill[fill.Count - 1].X, _plot.Bottom, fill[0].X, _plot.Bottom);
                    path.CloseFigure();
                    using (SolidBrush fb = new SolidBrush(Color.FromArgb(26, color)))
                        g.FillPath(fb, path);
                }
                using (Pen p = new Pen(color, 1.6f))
                    g.DrawLines(p, fill.ToArray());
            }
            else if (pts.Count == 1)
            {
                using (SolidBrush b = new SolidBrush(color))
                    g.FillEllipse(b, pts[0].X - 2.5f, pts[0].Y - 2.5f, 5, 5);
            }

            DrawHover(g);
            DrawZoomBox(g);
            PositionScroll();
        }

        private void DrawZoomBox(Graphics g)
        {
            if (!_boxZooming || _boxRect.Width < 2 || _boxRect.Height < 2) return;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 0, 120, 215)))
            using (Pen p = new Pen(Color.FromArgb(120, 0, 120, 215)))
            {
                g.FillRectangle(b, _boxRect);
                g.DrawRectangle(p, _boxRect);
            }
        }

        private string YAxisTitle()
        {
            switch (_metric)
            {
                case 0: return Lang.T("chart.y.pct");
                case 1: return Lang.T("chart.y.power");
                case 2: return Lang.T("chart.y.volt");
                case 3: return Lang.T("chart.y.full");
                case 4: return Lang.T("chart.y.left");
                default: return Lang.T("chart.y.temp");
            }
        }

        private int XTitleY()
        {
            return _plot.Bottom + 6 + _axisFont.Height + 2;
        }

        private Rectangle ComputePlotRect(Graphics g, int yLabelWidth, bool hasScroll)
        {
            int top = _axisFont.Height + 8;
            int bottom = 6 + _axisFont.Height + 3 + _axisTitleFont.Height + 6
                + (hasScroll ? 18 : 4);
            int left = 30 + yLabelWidth + 8;
            int right = 18;
            return new Rectangle(
                left,
                top,
                Math.Max(40, Width - left - right),
                Math.Max(40, Height - top - bottom));
        }

        private int EstimateYLabelWidth()
        {
            // 无数据/空态时的保守宽度，避免 Y 轴标题贴边。
            return _axisFont.Height * 4;
        }

        private int MeasureYLabelWidth(Graphics g)
        {
            float max = 0;
            for (int i = 0; i <= 4; i++)
            {
                double v = _yMin + (_yMax - _yMin) * i / 4.0;
                SizeF sz = g.MeasureString(FormatY(v), _axisFont);
                if (sz.Width > max) max = sz.Width;
            }
            return (int)Math.Ceiling(max);
        }

        private void DrawAxisTitles(Graphics g)
        {
            string xTitle = Lang.T("chart.xTime");
            SizeF xs = g.MeasureString(xTitle, _axisTitleFont);
            g.DrawString(xTitle, _axisTitleFont, TextBrush,
                _plot.Left + (_plot.Width - xs.Width) / 2, XTitleY());

            string yTitle = YAxisTitle();
            GraphicsState state = g.Save();
            g.TranslateTransform(15, _plot.Top + _plot.Height / 2f);
            g.RotateTransform(-90);
            SizeF ys = g.MeasureString(yTitle, _axisTitleFont);
            g.DrawString(yTitle, _axisTitleFont, TextBrush, -ys.Width / 2f, -ys.Height / 2f);
            g.Restore(state);
        }

        private string NoDataText()
        {
            if (_data.Count == 0) return Lang.T("chart.empty");

            bool anyValid = false;
            for (int i = 0; i < _data.Count; i++)
            {
                double v;
                if (TryValue(_data[i], out v)) { anyValid = true; break; }
            }

            if (!anyValid)
                return _metric == 5 ? Lang.T("chart.noTemp") : Lang.T("chart.empty");

            // 数据存在，但都不在当前缩放/时间窗口内
            return Lang.T("chart.emptyRange");
        }

        private void ComputeYRange(double yMin, double yMax, int valid)
        {
            if (_metric == 0 && PercentFixed)
            {
                _yMin = 0;
                _yMax = 100;
                return;
            }

            if (_metric == 1)
            {
                double a = Math.Max(Math.Abs(yMin), Math.Abs(yMax));
                if (a < 1) a = 1;
                a *= 1.12;
                _yMin = -a;
                _yMax = a;
                return;
            }

            double span = yMax - yMin;
            double eps = MinYSpan();
            if (span < eps)
            {
                double m = (yMax + yMin) / 2;
                yMin = m - eps / 2;
                yMax = m + eps / 2;
                span = eps;
            }

            // 小比例边距：既贴紧最大/最小值，又不让点压在边框上
            double pad = Math.Max(span * 0.06, eps * 0.25);
            yMin -= pad;
            yMax += pad;

            if ((_metric == 3 || _metric == 4) && yMin < 0) yMin = 0;
            _yMin = yMin;
            _yMax = yMax;
        }

        /// <summary>仅用于常数/近常数序列避免除零，不是常规显示跨度。</summary>
        private double MinYSpan()
        {
            switch (_metric)
            {
                case 0: return 0.5;     // 电量 %
                case 2: return 0.04;    // 电压 V
                case 3:
                case 4: return 0.2;     // 容量 Wh
                case 5: return 0.5;     // 温度 ℃
                default: return 0.2;    // 功率 W（功率另有对称量程）
            }
        }

        private float XOf(double ticks)
        {
            return _plot.Left + (float)((ticks - _t0) / (_t1 - _t0) * _plot.Width);
        }

        private float YOf(double v)
        {
            return _plot.Bottom - (float)((v - _yMin) / (_yMax - _yMin) * _plot.Height);
        }

        private void DrawYGrid(Graphics g)
        {
            for (int i = 0; i <= 4; i++)
            {
                double v = _yMin + (_yMax - _yMin) * i / 4.0;
                float y = YOf(v);
                g.DrawLine(GridPen, _plot.Left, y, _plot.Right, y);
                g.DrawLine(AxisPen, _plot.Left - 4, y, _plot.Left, y);

                string txt = FormatY(v);
                SizeF sz = g.MeasureString(txt, _axisFont);
                g.DrawString(txt, _axisFont, TextBrush, _plot.Left - sz.Width - 7, y - sz.Height / 2);
            }

            g.DrawLine(AxisPen, _plot.Left, _plot.Top, _plot.Left, _plot.Bottom);

            if (_metric == 1 && _yMin < 0 && _yMax > 0)
            {
                float zy = YOf(0);
                g.DrawLine(ZeroPen, _plot.Left, zy, _plot.Right, zy);
            }
        }

        private static readonly long[] TimeSteps = new long[]
        {
            TimeSpan.TicksPerSecond, 2 * TimeSpan.TicksPerSecond, 5 * TimeSpan.TicksPerSecond,
            10 * TimeSpan.TicksPerSecond, 15 * TimeSpan.TicksPerSecond, 30 * TimeSpan.TicksPerSecond,
            TimeSpan.TicksPerMinute, 2 * TimeSpan.TicksPerMinute, 5 * TimeSpan.TicksPerMinute,
            10 * TimeSpan.TicksPerMinute, 15 * TimeSpan.TicksPerMinute, 30 * TimeSpan.TicksPerMinute,
            TimeSpan.TicksPerHour, 2 * TimeSpan.TicksPerHour, 3 * TimeSpan.TicksPerHour,
            6 * TimeSpan.TicksPerHour, 12 * TimeSpan.TicksPerHour, TimeSpan.TicksPerDay,
            2 * TimeSpan.TicksPerDay, 7 * TimeSpan.TicksPerDay
        };

        private long NiceTimeStep(double spanTicks)
        {
            double raw = spanTicks / Math.Max(3, Math.Min(8, _plot.Width / 120.0));
            for (int i = 0; i < TimeSteps.Length; i++)
                if (TimeSteps[i] >= raw) return TimeSteps[i];
            return 14 * TimeSpan.TicksPerDay;
        }

        private static string FormatTimeTick(DateTime dt, long step)
        {
            if (step < TimeSpan.TicksPerMinute)
                return dt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (step < TimeSpan.TicksPerDay)
                return dt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);
            return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private void DrawXAxis(Graphics g)
        {
            long step = NiceTimeStep(_t1 - _t0);
            long start = (long)(_t0 / step) * step;

            g.DrawLine(AxisPen, _plot.Left, _plot.Bottom, _plot.Right, _plot.Bottom);

            for (long tt = start; tt <= _t1; tt += step)
            {
                if (tt < _t0) continue;
                float x = XOf(tt);
                if (x < _plot.Left - 1 || x > _plot.Right + 1) continue;

                g.DrawLine(GridPen, x, _plot.Top, x, _plot.Bottom);
                g.DrawLine(AxisPen, x, _plot.Bottom, x, _plot.Bottom + 4);

                DateTime dt = new DateTime(tt);
                string txt = FormatTimeTick(dt, step);
                SizeF sz = g.MeasureString(txt, _axisFont);
                float lx = x - sz.Width / 2f;
                if (lx < _plot.Left) lx = _plot.Left;
                if (lx + sz.Width > _plot.Right) lx = _plot.Right - sz.Width;
                g.DrawString(txt, _axisFont, TextBrush, lx, _plot.Bottom + 6);
            }
        }

        private void DrawEmpty(Graphics g, string text)
        {
            SizeF sz = g.MeasureString(text, _emptyFont);
            g.DrawString(text, _emptyFont, MutedBrush,
                _plot.Left + (_plot.Width - sz.Width) / 2,
                _plot.Top + (_plot.Height - sz.Height) / 2);
        }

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

        // ---------------- 十字光标 ----------------

        private int FindNearestIndex(int mouseX)
        {
            if (_data.Count == 0 || _t1 <= _t0) return -1;
            double target = _t0 + (mouseX - _plot.Left) / (double)_plot.Width * (_t1 - _t0);

            // 二分找到时间下界
            int lo = 0, hi = _data.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_data[mid].Time.Ticks < target) lo = mid + 1;
                else hi = mid;
            }

            int best = -1;
            double bestDist = double.MaxValue;
            // 向两侧各找一小段，跳过该指标无效的点（如温度缺失）
            for (int dir = -1; dir <= 1; dir += 2)
            {
                for (int k = 0; k < 60; k++)
                {
                    int idx = lo + dir * k;
                    if (idx < 0 || idx >= _data.Count) break;
                    Sample s = _data[idx];
                    double v;
                    if (!TryValue(s, out v)) continue;
                    double tt = s.Time.Ticks;
                    if (tt < _t0 || tt > _t1) continue;
                    double dx = Math.Abs(XOf(tt) - mouseX);
                    if (dx < bestDist) { bestDist = dx; best = idx; }
                    break; // 该方向最近的有效点即可
                }
            }
            if (bestDist > 40) return -1;
            return best;
        }

        private void DrawHover(Graphics g)
        {
            if (_hoverIndex < 0 || _hoverIndex >= _data.Count) return;
            Sample s = _data[_hoverIndex];
            double v;
            if (!TryValue(s, out v)) return;

            float x = XOf(s.Time.Ticks);
            float y = YOf(v);
            Color c = LineColor();

            using (Pen dash = new Pen(Color.FromArgb(170, 175, 182)) { DashStyle = DashStyle.Dash })
                g.DrawLine(dash, x, _plot.Top, x, _plot.Bottom);
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillEllipse(Brushes.White, x - 4, y - 4, 8, 8);
                g.FillEllipse(b, x - 3, y - 3, 6, 6);
            }

            string l1 = s.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            string l2 = FormatTip(s);
            SizeF s1 = g.MeasureString(l1, _tipFont);
            SizeF s2 = g.MeasureString(l2, _tipFont);
            float w = Math.Max(s1.Width, s2.Width) + 14;
            float h = s1.Height + s2.Height + 10;
            float bx = x + 12;
            float by = y - h - 8;
            if (bx + w > _plot.Right) bx = x - w - 12;
            if (by < _plot.Top) by = y + 10;
            if (by + h > _plot.Bottom) by = _plot.Bottom - h;

            RectangleF box = new RectangleF(bx, by, w, h);
            using (GraphicsPath rp = RoundedRect(box, 5))
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(248, 249, 251)))
            using (Pen bp = new Pen(Color.FromArgb(214, 218, 224)))
            {
                g.FillPath(bb, rp);
                g.DrawPath(bp, rp);
            }
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(110, 116, 124)))
                g.DrawString(l1, _tipFont, tb, bx + 7, by + 5);
            using (SolidBrush vb = new SolidBrush(Color.FromArgb(35, 38, 42)))
                g.DrawString(l2, _tipFont, vb, bx + 7, by + 5 + s1.Height);
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------------- 鼠标交互 ----------------

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Focus();
        }

        private void UpdateCursor()
        {
            if (_mode == 1) Cursor = Cursors.Cross;
            else if (_mode == 2) Cursor = Cursors.Default;
            else Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mouseX = e.X;
            _mouseY = e.Y;

            if (_boxZooming)
            {
                int x0 = Math.Max(_plot.Left, Math.Min(_boxStart.X, e.X));
                int y0 = Math.Max(_plot.Top, Math.Min(_boxStart.Y, e.Y));
                int x1 = Math.Min(_plot.Right, Math.Max(_boxStart.X, e.X));
                int y1 = Math.Min(_plot.Bottom, Math.Max(_boxStart.Y, e.Y));
                _boxRect = new Rectangle(x0, y0, x1 - x0, y1 - y0);
                Invalidate();
                return;
            }

            if (_dragging)
            {
                double span = _dragT1 - _dragT0;
                double shift = -(e.X - _dragX) / (double)_plot.Width * span;
                _t0 = _dragT0 + shift;
                _t1 = _dragT1 + shift;
                ClampWindow();
                UpdateScroll();
                Invalidate();
                return;
            }

            if (_mode != 2 || e.X < _plot.Left || e.X > _plot.Right || e.Y < _plot.Top || e.Y > _plot.Bottom)
            {
                if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
                return;
            }

            int idx = FindNearestIndex(e.X);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _data.Count == 0) return;
            if (e.X < _plot.Left || e.X > _plot.Right || e.Y < _plot.Top || e.Y > _plot.Bottom) return;

            if (_mode == 1)
            {
                _boxZooming = true;
                _boxStart = e.Location;
                _boxRect = new Rectangle(e.X, e.Y, 0, 0);
            }
            else if (_mode == 0)
            {
                _dragging = true;
                _dragX = e.X;
                _dragT0 = _t0;
                _dragT1 = _t1;
                _following = false;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (_boxZooming)
            {
                _boxZooming = false;
                Rectangle r = _boxRect;
                _boxRect = Rectangle.Empty;
                if (r.Width >= 6 && _t1 > _t0)
                {
                    double a = XToTime(r.Left);
                    double b = XToTime(r.Right);
                    if (b > a)
                    {
                        _t0 = a;
                        _t1 = b;
                        _following = false;
                        ClampWindow();
                        UpdateScroll();
                    }
                }
                Invalidate();
            }

            if (_dragging)
            {
                _dragging = false;
                UpdateFollowing();
                UpdateScroll();
            }
            UpdateCursor();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_boxZooming && _hoverIndex != -1)
            {
                _hoverIndex = -1;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_data.Count == 0 || _t1 <= _t0) return;

            double anchor = XToTime(e.X);
            if (anchor < _t0) anchor = _t0;
            if (anchor > _t1) anchor = _t1;
            ZoomAt(anchor, e.Delta > 0 ? 0.8 : 1.25);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Add || keyData == Keys.Subtract) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus) ZoomCenter(0.8);
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus) ZoomCenter(1.25);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            ResetView();
        }

        // ---------------- 右键菜单 ----------------

        private void BuildMenu()
        {
            _menu = new ContextMenuStrip();
            _miReset = new ToolStripMenuItem(Lang.T("chart.reset"));
            _miSave = new ToolStripMenuItem(Lang.T("chart.savePng"));
            _miCopy = new ToolStripMenuItem(Lang.T("chart.copy"));
            _miLockPct = new ToolStripMenuItem(Lang.T("chart.lockPct"));
            _miLockPct.CheckOnClick = true;
            _miLockPct.Checked = PercentFixed;
            _miReset.Click += delegate { ResetView(); };
            _miSave.Click += delegate { SavePng(); };
            _miCopy.Click += delegate { CopyPng(); };
            _miLockPct.Click += delegate
            {
                PercentFixed = _miLockPct.Checked;
                Config.Current.PctFixed = PercentFixed;
                Config.Current.Save();
                Invalidate();
            };
            _menu.Items.Add(_miReset);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miSave);
            _menu.Items.Add(_miCopy);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miLockPct);
            ContextMenuStrip = _menu;
        }

        private void UpdateLockMenu()
        {
            if (_miLockPct == null) return;
            _miLockPct.Visible = _metric == 0;
            _miLockPct.Checked = PercentFixed;
        }

        private Bitmap RenderBitmap()
        {
            bool scrollVisible = _scroll != null && _scroll.Visible;
            _exporting = true;
            if (_scroll != null) _scroll.Hide();
            try
            {
                Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                return bmp;
            }
            finally
            {
                _exporting = false;
                if (scrollVisible) UpdateScroll();
            }
        }

        private void SavePng()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = Lang.T("dlg.pngFilter");
                dlg.FileName = "battery-chart-" + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + ".png";
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    using (Bitmap bmp = RenderBitmap())
                        bmp.Save(dlg.FileName, ImageFormat.Png);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(FindForm(), ex.Message, Lang.T("msg.title"));
                }
            }
        }

        private void CopyPng()
        {
            try
            {
                using (Bitmap bmp = RenderBitmap())
                    Clipboard.SetImage(bmp);
                Form f = FindForm();
                if (f != null && f is MainForm) ((MainForm)f).ShowTransient(Lang.T("chart.copied"));
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _axisFont.Dispose();
                _axisTitleFont.Dispose();
                _tipFont.Dispose();
                _emptyFont.Dispose();
                if (_scroll != null) _scroll.Dispose();
                if (_menu != null) _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
