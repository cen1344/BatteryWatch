using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatteryWatch
{
    internal sealed class MainForm : Form
    {
        private System.Windows.Forms.Timer _timer;
        private NotifyIcon _tray;
        private Icon _trayIcon;
        private ChartPanel _chart;
        private DataGridView _grid;
        private ToolTip _tip;

        private Label _capPercent, _capState, _capPower, _capCap, _capTemp, _capEta;
        private Label _lblPercent, _lblState, _lblPower, _lblCap, _lblTempValue, _lblEta;
        private Label _lblInterval, _lblDataDirTitle, _lblFooter, _capLang, _capRange;
        private Label _lblDataDir;
        private NumericUpDown _numInterval;
        private CheckBox _chkAutoStart, _chkCheck;
        private ComboBox _cmbLang, _cmbCheckHour, _cmbRange;
        private Button _btnNow, _btnRefresh, _btnExportCsv, _btnExportReport, _btnOpenFolder, _btnChangeDir, _btnCheckNow;

        private bool _exiting;
        private bool _balloonShown;
        private bool _applyingLanguage;
        private bool _compact;

        // 采样 / 提醒状态
        private Sample _prev;
        private int _lastPercent = -1;
        private DateTime _lastJumpAlert = DateTime.MinValue;
        private int _writeFailShown;

        // 托盘图标状态（只在档位变化时重画）
        private int _iconBucket = -2;
        private bool _iconCharging;
        private bool _iconAlert;

        // 每日体检
        private bool _anomaly;
        private string _anomalyText = "";

        // 表格刷新去抖
        private int _renderedRows = -1;
        private string _renderedTop = "";

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "BatteryWatch";

        public MainForm(bool startMinimized)
        {
            Text = Lang.T("app.title");
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(245, 246, 248);
            Icon = TrayIconFactory.Create();

            ApplyScreenSize();
            BuildUi();
            BuildTray();
            ApplyLanguage();

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = Math.Max(5, Config.Current.IntervalSeconds) * 1000;
            _timer.Tick += TimerTick;
            _timer.Start();

            if (startMinimized)
            {
                ShowInTaskbar = false;
                WindowState = FormWindowState.Minimized;
            }
        }

        /// <summary>按当前屏幕工作区给窗口尺寸与最小尺寸，小屏/高分屏都不会一打开就超出边界。</summary>
        private void ApplyScreenSize()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(1080, Math.Max(720, wa.Width - 120));
            int h = Math.Min(820, Math.Max(520, wa.Height - 100));
            Size = new Size(w, h);

            int minW = Math.Min(900, Math.Max(620, wa.Width - 80));
            int minH = Math.Min(620, Math.Max(460, wa.Height - 120));
            MinimumSize = new Size(minW, minH);
        }

        // ---------------- 界面 ----------------

        private void BuildUi()
        {
            // 五行网格：状态栏 / 图表(58%) / 记录表(42%) / 设置行(自动) / 操作行(自动)
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 5;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.BackColor = Color.FromArgb(245, 246, 248);
            Controls.Add(root);

            // ---- 顶部统计 ----
            Panel top = new Panel();
            top.Dock = DockStyle.Fill;
            top.Margin = new Padding(0);
            top.BackColor = Color.White;
            root.Controls.Add(top, 0, 0);
            top.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(228, 231, 235)))
                    e.Graphics.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1);
            };

            TableLayoutPanel stats = new TableLayoutPanel();
            stats.Dock = DockStyle.Fill;
            stats.Padding = new Padding(14, 8, 14, 6);
            stats.ColumnCount = 6;
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 12f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 11f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));
            stats.RowCount = 2;
            stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            top.Controls.Add(stats);

            _lblPercent = AddStat(stats, 0, out _capPercent, "—");
            _lblPercent.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            _lblPercent.ForeColor = Color.FromArgb(0, 130, 115);
            _lblState = AddStat(stats, 1, out _capState, "—");
            _lblPower = AddStat(stats, 2, out _capPower, "—");
            _lblCap = AddStat(stats, 3, out _capCap, "—");
            _lblTempValue = AddStat(stats, 4, out _capTemp, "—");
            _lblEta = AddStat(stats, 5, out _capEta, "—");

            // ---- 图表 ----
            _chart = new ChartPanel();
            _chart.Dock = DockStyle.Fill;
            _chart.Margin = new Padding(0);
            _chart.MinimumSize = new Size(0, 120);
            root.Controls.Add(_chart, 0, 1);

            // ---- 记录表 ----
            Panel gridHost = new Panel();
            gridHost.Dock = DockStyle.Fill;
            gridHost.Margin = new Padding(0);
            gridHost.Padding = new Padding(10, 6, 10, 6);
            gridHost.BackColor = Color.FromArgb(245, 246, 248);
            gridHost.MinimumSize = new Size(0, 96);
            root.Controls.Add(gridHost, 0, 2);

            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.None;
            _grid.RowHeadersVisible = false;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.ReadOnly = true;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.ColumnHeadersHeight = 28;
            _grid.RowTemplate.Height = 24;
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(243, 244, 246);
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(224, 242, 239);
            _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
            _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 250, 251);
            AddColumn("t", 128);
            AddColumn("pct", 50);
            AddColumn("st", 74);
            AddColumn("rem", 74);
            AddColumn("full", 74);
            AddColumn("rate", 70);
            AddColumn("volt", 66);
            AddColumn("temp", 62);
            AddColumn("health", 66);
            gridHost.Controls.Add(_grid);

            // ---- 设置行 ----
            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill;
            row1.AutoSize = true;
            row1.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row1.WrapContents = true;
            row1.Padding = new Padding(10, 7, 10, 3);
            row1.Margin = new Padding(0);
            row1.BackColor = Color.White;
            root.Controls.Add(row1, 0, 3);

            _lblInterval = MakeCaption("采样间隔(秒)");
            row1.Controls.Add(_lblInterval);

            _numInterval = new NumericUpDown();
            _numInterval.Minimum = 5;
            _numInterval.Maximum = 3600;
            _numInterval.Value = Math.Max(5, Math.Min(3600, Config.Current.IntervalSeconds));
            _numInterval.Width = 58;
            _numInterval.Margin = new Padding(0, 2, 12, 0);
            _numInterval.ValueChanged += IntervalChanged;
            row1.Controls.Add(_numInterval);

            _chkAutoStart = new CheckBox();
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Margin = new Padding(0, 5, 14, 0);
            _chkAutoStart.Checked = IsAutoStart();
            _chkAutoStart.CheckedChanged += AutoStartChanged;
            row1.Controls.Add(_chkAutoStart);

            _capLang = MakeCaption("语言");
            row1.Controls.Add(_capLang);

            _cmbLang = new ComboBox();
            _cmbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLang.Width = 88;
            _cmbLang.Margin = new Padding(0, 2, 14, 0);
            _cmbLang.Items.Add("中文");
            _cmbLang.Items.Add("English");
            _cmbLang.SelectedIndex = Config.Current.Language == 1 ? 1 : 0;
            _cmbLang.SelectedIndexChanged += LanguageChanged;
            row1.Controls.Add(_cmbLang);

            _chkCheck = new CheckBox();
            _chkCheck.AutoSize = true;
            _chkCheck.Margin = new Padding(0, 5, 8, 0);
            _chkCheck.Checked = Config.Current.CheckEnabled;
            _chkCheck.CheckedChanged += CheckEnabledChanged;
            row1.Controls.Add(_chkCheck);

            _cmbCheckHour = new ComboBox();
            _cmbCheckHour.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbCheckHour.Width = 62;
            _cmbCheckHour.Margin = new Padding(0, 2, 14, 0);
            for (int hh = 0; hh < 24; hh++) _cmbCheckHour.Items.Add(hh.ToString("00", CultureInfo.InvariantCulture) + ":00");
            int selHour = Math.Max(0, Math.Min(23, Config.Current.CheckHour));
            _cmbCheckHour.SelectedIndex = selHour;
            _cmbCheckHour.SelectedIndexChanged += CheckHourChanged;
            _cmbCheckHour.Enabled = Config.Current.CheckEnabled;
            row1.Controls.Add(_cmbCheckHour);

            _lblDataDirTitle = MakeCaption("数据目录");
            row1.Controls.Add(_lblDataDirTitle);

            _lblDataDir = new Label();
            _lblDataDir.AutoSize = false;
            _lblDataDir.AutoEllipsis = true;
            _lblDataDir.Size = new Size(240, 24);
            _lblDataDir.TextAlign = ContentAlignment.MiddleLeft;
            _lblDataDir.ForeColor = Color.FromArgb(90, 96, 104);
            _lblDataDir.Margin = new Padding(0, 3, 6, 0);
            row1.Controls.Add(_lblDataDir);

            _btnChangeDir = MakeButton(92, 26);
            _btnChangeDir.Margin = new Padding(0, 2, 0, 0);
            _btnChangeDir.Click += delegate { ChangeDataDir(); };
            row1.Controls.Add(_btnChangeDir);

            // ---- 操作行 ----
            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.AutoSize = true;
            row2.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row2.WrapContents = true;
            row2.Padding = new Padding(10, 3, 10, 7);
            row2.Margin = new Padding(0);
            row2.BackColor = Color.White;
            root.Controls.Add(row2, 0, 4);

            _btnNow = MakeButton(92, 30);
            _btnNow.Click += delegate { TakeSample(true); };
            row2.Controls.Add(_btnNow);

            _btnRefresh = MakeButton(66, 30);
            _btnRefresh.Click += delegate { ReloadAll(); };
            row2.Controls.Add(_btnRefresh);

            _btnCheckNow = MakeButton(92, 30);
            _btnCheckNow.Click += delegate { RunCheck(true); };
            row2.Controls.Add(_btnCheckNow);

            _capRange = MakeCaption("导出范围");
            _capRange.Margin = new Padding(6, 7, 6, 0);
            row2.Controls.Add(_capRange);

            _cmbRange = new ComboBox();
            _cmbRange.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbRange.Width = 110;
            _cmbRange.Margin = new Padding(0, 4, 10, 0);
            row2.Controls.Add(_cmbRange);

            _btnExportCsv = MakeButton(100, 30);
            _btnExportCsv.Click += delegate { ExportCsv(); };
            row2.Controls.Add(_btnExportCsv);

            _btnExportReport = MakeButton(100, 30);
            _btnExportReport.BackColor = Color.FromArgb(0, 150, 136);
            _btnExportReport.ForeColor = Color.White;
            _btnExportReport.FlatStyle = FlatStyle.Flat;
            _btnExportReport.FlatAppearance.BorderSize = 0;
            _btnExportReport.Click += delegate { ExportReport(); };
            row2.Controls.Add(_btnExportReport);

            _btnOpenFolder = MakeButton(84, 30);
            _btnOpenFolder.Click += delegate { OpenFolder(); };
            row2.Controls.Add(_btnOpenFolder);

            _lblFooter = new Label();
            _lblFooter.AutoSize = true;
            _lblFooter.ForeColor = Color.FromArgb(130, 136, 144);
            _lblFooter.Margin = new Padding(8, 8, 0, 0);
            row2.Controls.Add(_lblFooter);

            _tip = new ToolTip();
            _tip.AutoPopDelay = 8000;
        }

        private static Label MakeCaption(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = Color.FromArgb(120, 126, 134);
            l.Margin = new Padding(0, 7, 8, 0);
            return l;
        }

        private Label AddStat(TableLayoutPanel host, int col, out Label caption, string value)
        {
            Label c = new Label();
            c.AutoSize = true;
            c.ForeColor = Color.FromArgb(140, 140, 140);
            c.Font = new Font("Microsoft YaHei UI", 8f);
            c.Margin = new Padding(2, 0, 2, 0);
            host.Controls.Add(c, col, 0);
            caption = c;

            Label v = new Label();
            v.Text = value;
            v.AutoSize = true;
            v.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold);
            v.ForeColor = Color.FromArgb(40, 40, 40);
            v.Margin = new Padding(2, 2, 2, 0);
            host.Controls.Add(v, col, 1);
            return v;
        }

        private static Button MakeButton(int width, int height)
        {
            Button b = new Button();
            b.Size = new Size(width, height);
            b.FlatStyle = FlatStyle.System;
            b.Margin = new Padding(0, 0, 6, 0);
            return b;
        }

        private void AddColumn(string name, float weight)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.FillWeight = weight;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.Columns.Add(c);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            bool compact = Width < 980;
            if (compact != _compact)
            {
                _compact = compact;
                float size = compact ? 10f : 11.5f;
                Font f = new Font("Microsoft YaHei UI", size, FontStyle.Bold);
                _lblState.Font = f;
                _lblPower.Font = f;
                _lblCap.Font = f;
                _lblTempValue.Font = f;
                _lblEta.Font = f;
                _lblPercent.Font = new Font("Microsoft YaHei UI", compact ? 13f : 15f, FontStyle.Bold);
            }

            if (_lblDataDir != null)
            {
                _lblDataDir.Width = Math.Max(110, Math.Min(220, Width / 4));
            }
        }

        /// <summary>语言切换：所有可见文字在这里统一刷新，不再重新读盘。</summary>
        private void ApplyLanguage()
        {
            _applyingLanguage = true;

            Text = Lang.T("app.title");
            _capPercent.Text = Lang.T("stat.percent");
            _capState.Text = Lang.T("stat.state");
            _capPower.Text = Lang.T("stat.power");
            _capCap.Text = Lang.T("stat.cap");
            _capTemp.Text = Lang.T("stat.temp");
            _capEta.Text = Lang.T("stat.eta");

            _lblInterval.Text = Lang.T("lbl.interval");
            _chkAutoStart.Text = Lang.T("lbl.autostart");
            _capLang.Text = Lang.T("lbl.lang");
            _chkCheck.Text = Lang.T("lbl.checkHour");
            _capRange.Text = Lang.T("lbl.range");
            _lblDataDirTitle.Text = Lang.T("lbl.datadir");
            _btnChangeDir.Text = Lang.T("btn.changeDir");
            _btnNow.Text = Lang.T("btn.now");
            _btnRefresh.Text = Lang.T("btn.refresh");
            _btnCheckNow.Text = Lang.T("btn.checkNow");
            _btnExportCsv.Text = Lang.T("btn.exportCsv");
            _btnExportReport.Text = Lang.T("btn.exportReport");
            _btnOpenFolder.Text = Lang.T("btn.openFolder");

            _grid.Columns["t"].HeaderText = Lang.T("col.time");
            _grid.Columns["pct"].HeaderText = Lang.T("col.percent");
            _grid.Columns["st"].HeaderText = Lang.T("col.state");
            _grid.Columns["rem"].HeaderText = Lang.T("col.remaining");
            _grid.Columns["full"].HeaderText = Lang.T("col.full");
            _grid.Columns["rate"].HeaderText = Lang.T("col.rate");
            _grid.Columns["volt"].HeaderText = Lang.T("col.voltage");
            _grid.Columns["temp"].HeaderText = Lang.T("col.temp");
            _grid.Columns["health"].HeaderText = Lang.T("col.health");

            SyncRangeItems();
            UpdateDataDirLabel();
            BuildTrayMenu();
            _chart.Invalidate();

            _applyingLanguage = false;

            if (_lblPercent.Text != "—") RefreshView(false);
        }

        private void SyncRangeItems()
        {
            int idx = _cmbRange.SelectedIndex;
            if (idx < 0) idx = 0;
            _cmbRange.BeginUpdate();
            _cmbRange.Items.Clear();
            _cmbRange.Items.Add(Lang.T("range.all"));
            _cmbRange.Items.Add(Lang.T("range.today"));
            _cmbRange.Items.Add(Lang.T("range.week"));
            _cmbRange.Items.Add(Lang.T("range.month"));
            _cmbRange.SelectedIndex = idx;
            _cmbRange.EndUpdate();
        }

        private void UpdateDataDirLabel()
        {
            _lblDataDir.Text = Config.Current.DataDir;
            if (_tip != null) _tip.SetToolTip(_lblDataDir, Config.Current.DataDir);
        }

        // ---------------- 托盘 ----------------

        private void BuildTray()
        {
            _tray = new NotifyIcon();
            _trayIcon = TrayIconFactory.Create();
            _tray.Icon = _trayIcon;
            _tray.Text = "BatteryWatch";
            _tray.Visible = true;
            _tray.DoubleClick += delegate { RestoreWindow(); };
            BuildTrayMenu();
        }

        private void BuildTrayMenu()
        {
            if (_tray == null) return;
            ContextMenuStrip old = _tray.ContextMenuStrip;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(Lang.T("tray.show"), null, delegate { RestoreWindow(); });
            menu.Items.Add(Lang.T("tray.now"), null, delegate { TakeSample(true); });
            menu.Items.Add(Lang.T("btn.checkNow"), null, delegate { RunCheck(true); });
            menu.Items.Add("-");
            menu.Items.Add(Lang.T("tray.exportCsv"), null, delegate { ExportCsv(); });
            menu.Items.Add(Lang.T("tray.exportReport"), null, delegate { ExportReport(); });
            menu.Items.Add("-");
            menu.Items.Add(Lang.T("tray.exit"), null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();
        }

        /// <summary>托盘图标 + 提示文字：档位/充电/异常任一变化才重画，避免每分钟造一个 Icon 泄漏 GDI。</summary>
        private void UpdateTray(Sample s)
        {
            if (_tray == null) return;

            int bucket = s.Percent < 0 ? -1 : s.Percent / 5;
            if (bucket != _iconBucket || s.Charging != _iconCharging || _anomaly != _iconAlert)
            {
                Icon fresh = TrayIconFactory.CreateBattery(s.Percent, s.Charging, _anomaly);
                Icon old = _trayIcon;
                _trayIcon = fresh;
                _tray.Icon = fresh;
                if (old != null && old != fresh) old.Dispose();

                _iconBucket = bucket;
                _iconCharging = s.Charging;
                _iconAlert = _anomaly;
            }

            string text = Lang.F("tray.tip", s.Percent, s.Watts);
            if (_anomaly) text += "  !";
            if (text.Length > 62) text = text.Substring(0, 62);
            try { _tray.Text = text; }
            catch { }
        }

        // ---------------- 采样 ----------------

        private void TimerTick(object sender, EventArgs e)
        {
            TakeSample(false);
        }

        private void TakeSample(bool manual)
        {
            Sample s = Battery.Read(Config.Current.DesignCapacity);

            if (!Store.Append(s))
            {
                if (_writeFailShown == 0)
                {
                    _writeFailShown = 1;
                    string msg = Lang.F("msg.writeFail", Store.LastError);
                    _lblFooter.Text = msg.Replace("\r\n", " ");
                    if (_tray != null) _tray.ShowBalloonTip(4000, Lang.T("msg.title"), msg, ToolTipIcon.Warning);
                }
            }
            else
            {
                _writeFailShown = 0;
            }

            UpdateStatLabels(s);
            UpdateTray(s);
            CheckJump(s);
            _lastPercent = s.Percent;

            if (manual && Visible) _lblFooter.Text = Lang.F("footer.saved", s.Time.ToString("HH:mm:ss"));

            // 每日体检：开关打开、到了设定时刻且今天还没做，就做一次
            DateTime now = DateTime.Now;
            string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Config.Current.CheckEnabled && now.Hour >= Config.Current.CheckHour
                && Config.Current.LastCheck != today)
                RunCheck(false);

            if (Visible && WindowState != FormWindowState.Minimized)
                RefreshView(false);
        }

        private void CheckJump(Sample s)
        {
            if (_prev == null || s.Percent < 0 || _prev.Percent < 0) { _prev = s; return; }
            double mins = (s.Time - _prev.Time).TotalMinutes;
            int d = s.Percent - _prev.Percent;
            if (mins > 0 && mins <= 15 && Math.Abs(d) >= 8
                && (DateTime.Now - _lastJumpAlert).TotalMinutes > 30)
            {
                _lastJumpAlert = DateTime.Now;
                if (_tray != null)
                    _tray.ShowBalloonTip(5000, Lang.T("balloon.jumpTitle"),
                        Lang.F("balloon.jump", _prev.Percent, s.Percent, (int)Math.Round(mins)),
                        ToolTipIcon.Warning);
            }
            _prev = s;
        }

        private void UpdateStatLabels(Sample s)
        {
            _lblPercent.Text = s.Percent >= 0 ? s.Percent + " %" : "—";
            _lblState.Text = Store.StateText(s);
            _lblPower.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} W / {1:0.00} V",
                s.Watts, s.Voltage / 1000.0);
            if (s.Full > 0)
                _lblCap.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0.0} Wh · {2:0}%",
                    s.Full / 1000.0, s.Design / 1000.0, s.HealthPercent);
            else
                _lblCap.Text = "—";

            if (s.HasTemp)
            {
                _lblTempValue.Text = s.TempC.ToString("0.0", CultureInfo.InvariantCulture) + " ℃";
                _lblTempValue.ForeColor = s.TempC >= 45 ? Color.FromArgb(200, 40, 40) : Color.FromArgb(40, 40, 40);
            }
            else
            {
                _lblTempValue.Text = "—";
                _lblTempValue.ForeColor = Color.FromArgb(40, 40, 40);
            }

            _lblEta.Text = EstimateText(s);
        }

        private static string EstimateText(Sample s)
        {
            if (s.Rate > 0 && s.Full > 0 && s.Remaining > 0)
            {
                double h = (s.Full - s.Remaining) / (double)s.Rate;
                if (h > 0 && h < 12) return Lang.F("eta.charge", FmtDuration(h));
            }
            if (s.Rate < 0 && s.Remaining > 0)
            {
                double h = s.Remaining / (double)(-s.Rate);
                if (h > 0 && h < 24) return Lang.F("eta.use", FmtDuration(h));
            }
            return "—";
        }

        private static string FmtDuration(double hours)
        {
            int totalMin = (int)Math.Round(hours * 60);
            if (totalMin < 60) return Lang.F("dur.min", totalMin);
            return Lang.F("dur.hour", totalMin / 60, totalMin % 60);
        }

        // ---------------- 每日体检 ----------------

        private void RunCheck(bool manual)
        {
            List<Sample> recent = Store.LoadSince(DateTime.Now.AddDays(-7), 20000);
            List<string> reasons = AnalyseAnomaly(recent);

            _anomaly = reasons.Count > 0;
            _anomalyText = _anomaly ? string.Join("；", reasons.ToArray()) : Lang.T("anomaly.none");

            Config.Current.LastCheck = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Config.Current.Save();

            // 立即刷新图标（把感叹号加上或去掉）
            _iconBucket = -2;
            if (_lastPercent >= 0)
            {
                Sample fake = new Sample();
                fake.Percent = _lastPercent;
                fake.Charging = _prev != null && _prev.Charging;
                UpdateTray(fake);
            }

            if (_tray != null)
            {
                _tray.ShowBalloonTip(6000, Lang.T("balloon.checkTitle"),
                    _anomaly ? Lang.F("balloon.anomaly", _anomalyText) : Lang.T("balloon.ok"),
                    _anomaly ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }

            if (Visible && WindowState != FormWindowState.Minimized) RefreshView(true);
        }

        /// <summary>体检规则：健康度 &lt; 70%、15 分钟内跳变 ≥ 8%、24 小时满充容量掉 &gt; 5%、温度越界。</summary>
        private static List<string> AnalyseAnomaly(List<Sample> list)
        {
            List<string> reasons = new List<string>();
            if (list.Count == 0) return reasons;

            Sample last = list[list.Count - 1];
            int design = last.Design > 0 ? last.Design : Config.Current.DesignCapacity;
            double health = (last.Full > 0 && design > 0) ? last.Full * 100.0 / design : 0;
            if (health > 0 && health < 70) reasons.Add(Lang.F("anomaly.health", health));

            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].Percent < 0 || list[i - 1].Percent < 0) continue;
                if ((list[i].Time - list[i - 1].Time).TotalMinutes > 15) continue;
                if (Math.Abs(list[i].Percent - list[i - 1].Percent) >= 8)
                {
                    reasons.Add(Lang.F("anomaly.jump", list[i - 1].Percent, list[i].Percent));
                    break;
                }
            }

            DateTime dayAgo = last.Time.AddHours(-24);
            int maxFull = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Time < dayAgo) continue;
                if (list[i].Full > maxFull) maxFull = list[i].Full;
            }
            if (maxFull > 0 && last.Full > 0)
            {
                double drop = (maxFull - last.Full) / 1000.0;
                if (drop > design * 0.05 / 1000.0) reasons.Add(Lang.F("anomaly.drop", drop));
            }

            double maxT = double.MinValue;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].HasTemp) continue;
                if (list[i].TempC > maxT) maxT = list[i].TempC;
            }
            if (maxT != double.MinValue && (maxT >= 45 || maxT < 0)) reasons.Add(Lang.F("anomaly.temp", maxT));

            return reasons;
        }

        // ---------------- 视图刷新 ----------------

        private void ReloadAll()
        {
            RefreshView(true);
        }

        /// <summary>
        /// 只读文件尾部（约 1.5 MB）刷新曲线；行数/最新时间没变就不重建表格，避免每次采样都闪一下。
        /// </summary>
        private void RefreshView(bool force)
        {
            List<Sample> data = Store.LoadTail(20000, 1500000);
            _chart.Data = data;
            _chart.Invalidate();

            int rows = Store.RowCount();
            string top = data.Count > 0 ? data[data.Count - 1].Time.Ticks.ToString(CultureInfo.InvariantCulture) : "";
            if (force || rows != _renderedRows || top != _renderedTop)
            {
                RebuildGrid(data);
                _renderedRows = rows;
                _renderedTop = top;
            }
            _lblFooter.Text = Lang.F("footer.count", rows);
        }

        private void RebuildGrid(List<Sample> data)
        {
            int scroll = -1;
            if (_grid.FirstDisplayedScrollingRowIndex > 0) scroll = _grid.FirstDisplayedScrollingRowIndex;

            _grid.SuspendLayout();
            _grid.Rows.Clear();
            int start = Math.Max(0, data.Count - 200);
            for (int i = data.Count - 1; i >= start; i--)
            {
                Sample s = data[i];
                _grid.Rows.Add(
                    s.Time.ToString("MM-dd HH:mm:ss"),
                    s.Percent >= 0 ? s.Percent + "%" : "-",
                    Store.StateText(s),
                    (s.Remaining / 1000.0).ToString("0.0", CultureInfo.InvariantCulture),
                    (s.Full / 1000.0).ToString("0.0", CultureInfo.InvariantCulture),
                    (s.Rate / 1000.0).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture),
                    (s.Voltage / 1000.0).ToString("0.00", CultureInfo.InvariantCulture),
                    s.HasTemp ? s.TempC.ToString("0.0", CultureInfo.InvariantCulture) : "-",
                    s.HealthPercent > 0 ? s.HealthPercent.ToString("0", CultureInfo.InvariantCulture) + "%" : "-");
            }
            if (scroll > 0 && scroll < _grid.Rows.Count) _grid.FirstDisplayedScrollingRowIndex = scroll;
            _grid.ResumeLayout();
        }

        // ---------------- 设置 ----------------

        private void IntervalChanged(object sender, EventArgs e)
        {
            Config.Current.IntervalSeconds = (int)_numInterval.Value;
            Config.Current.Save();
            if (_timer != null) _timer.Interval = Config.Current.IntervalSeconds * 1000;
        }

        private void CheckHourChanged(object sender, EventArgs e)
        {
            if (_applyingLanguage) return;
            Config.Current.CheckHour = _cmbCheckHour.SelectedIndex;
            Config.Current.Save();
        }

        /// <summary>每日体检开关：关掉后不再自动体检，并把托盘图标上的异常感叹号撤掉。</summary>
        private void CheckEnabledChanged(object sender, EventArgs e)
        {
            if (_applyingLanguage) return;
            bool on = _chkCheck.Checked;
            Config.Current.CheckEnabled = on;
            Config.Current.Save();
            if (_cmbCheckHour != null) _cmbCheckHour.Enabled = on;

            if (!on && _anomaly)
            {
                _anomaly = false;
                _anomalyText = "";
                _iconBucket = -2;                 // 逼一次重绘
                if (_lastPercent >= 0 && _tray != null)
                {
                    Sample fake = new Sample();
                    fake.Percent = _lastPercent;
                    fake.Charging = _prev != null && _prev.Charging;
                    UpdateTray(fake);
                }
            }
        }

        private void LanguageChanged(object sender, EventArgs e)
        {
            if (_applyingLanguage) return;
            Config.Current.Language = _cmbLang.SelectedIndex == 1 ? 1 : 0;
            Lang.Current = Config.Current.Language;
            Config.Current.Save();
            ApplyLanguage();
        }

        private bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        private void AutoStartChanged(object sender, EventArgs e)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (_chkAutoStart.Checked)
                        k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --minimized");
                    else
                        k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, Lang.T("msg.title"));
            }
        }

        private void ChangeDataDir()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = Lang.T("dir.title");
                dlg.SelectedPath = Config.Current.DataDir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                string oldCsv = Config.CsvPath;
                if (!Config.TrySetDataDir(dlg.SelectedPath))
                {
                    MessageBox.Show(Lang.T("dir.bad"), Lang.T("msg.title"));
                    return;
                }
                Config.Current.Save();

                string newCsv = Config.CsvPath;
                if (File.Exists(oldCsv) && !File.Exists(newCsv))
                {
                    if (MessageBox.Show(Lang.T("dir.move"), Lang.T("msg.title"),
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    {
                        try { File.Copy(oldCsv, newCsv, false); }
                        catch { }
                    }
                }
                Store.ResetCache();
                UpdateDataDirLabel();
                RefreshView(true);
            }
        }

        // ---------------- 导出 ----------------

        /// <summary>导出范围：0 全部 / 1 今天 / 2 近 7 天 / 3 近 30 天。</summary>
        private DateTime RangeFrom()
        {
            int i = _cmbRange == null ? 0 : _cmbRange.SelectedIndex;
            if (i == 1) return DateTime.Today;
            if (i == 2) return DateTime.Today.AddDays(-6);
            if (i == 3) return DateTime.Today.AddDays(-29);
            return DateTime.MinValue;
        }

        private void ExportCsv()
        {
            if (!File.Exists(Config.CsvPath))
            {
                MessageBox.Show(Lang.T("msg.noData"), Lang.T("msg.title"));
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = Lang.T("dlg.csvFilter");
                dlg.FileName = Lang.F("dlg.csvName", DateTime.Now.ToString("yyyyMMdd_HHmm"));
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int n = Store.ExportCsv(dlg.FileName, RangeFrom());
                    MessageBox.Show(Lang.F("msg.exported", n, dlg.FileName), Lang.T("msg.title"));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Lang.F("msg.fail", ex.Message), Lang.T("msg.title"));
                }
            }
        }

        private void ExportReport()
        {
            if (!File.Exists(Config.CsvPath))
            {
                MessageBox.Show(Lang.T("msg.noData"), Lang.T("msg.title"));
                return;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = Lang.T("dlg.htmlFilter");
                dlg.FileName = Lang.F("dlg.htmlName", DateTime.Now.ToString("yyyyMMdd_HHmm"));
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Report.Generate(dlg.FileName, RangeFrom());
                    if (MessageBox.Show(Lang.F("msg.reportDone", dlg.FileName), Lang.T("msg.title"),
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
                    {
                        try { System.Diagnostics.Process.Start(dlg.FileName); }
                        catch { }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(Lang.F("msg.fail", ex.Message), Lang.T("msg.title"));
                }
            }
        }

        private void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Config.Current.DataDir);
                System.Diagnostics.Process.Start("explorer.exe", Config.Current.DataDir);
            }
            catch { }
        }

        // ---------------- 窗口行为 ----------------

        private void RestoreWindow()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
            RefreshView(true);
        }

        private void ExitApp()
        {
            _exiting = true;
            if (_timer != null) _timer.Stop();
            if (_tray != null) _tray.Visible = false;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (WindowState != FormWindowState.Minimized) TakeSample(false);
            else ReloadAll();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 只有“确实要退出”的情况才真的关闭：托盘退出、系统关机、任务管理器结束任务
            bool allowExit = _exiting
                || e.CloseReason == CloseReason.WindowsShutDown
                || e.CloseReason == CloseReason.TaskManagerClosing
                || e.CloseReason == CloseReason.ApplicationExitCall;

            if (!allowExit)
            {
                e.Cancel = true;
                // 注意：这里绝对不能再改 ShowInTaskbar。
                // 在可见窗口上改它会让 WinForms 销毁并重建窗口句柄，
                // 正在处理的这次关闭请求就被打断，表现为“得点两次 × 才收进托盘”。
                // Hide() 之后窗口本来就没有任务栏按钮，不需要额外处理。
                Hide();
                if (!_balloonShown)
                {
                    _tray.ShowBalloonTip(4000, Lang.T("balloon.title"), Lang.T("balloon.text"), ToolTipIcon.Info);
                    _balloonShown = true;
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; }
                if (_tray != null)
                {
                    _tray.Visible = false;
                    ContextMenuStrip menu = _tray.ContextMenuStrip;
                    _tray.ContextMenuStrip = null;
                    if (menu != null) menu.Dispose();
                    _tray.Dispose();
                    _tray = null;
                }
                if (_trayIcon != null) { _trayIcon.Dispose(); _trayIcon = null; }
                if (_tip != null) { _tip.Dispose(); _tip = null; }
            }
            base.Dispose(disposing);
        }
    }
}
