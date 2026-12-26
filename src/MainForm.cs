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
        private ToolTip _tip;

        private MenuStrip _menu;
        private ToolStripMenuItem _mFile, _mData, _mSettings, _mHelp;
        private ToolStripMenuItem _miNow, _miRefresh, _miCheck, _miCsv, _miReport, _miFolder, _miExit;
        private ToolStripMenuItem _miChangeDir, _miAbout;

        private StatusStrip _status;
        private ToolStripStatusLabel _stCount, _stMsg, _stCheck;

        private Label _capPercent, _capState, _capPower, _capCap, _capTemp, _capEta;
        private Label _lblPercent, _lblState, _lblPower, _lblCap, _lblTempValue, _lblEta;
        private Label _lblInterval, _lblDataDirTitle, _capLang, _capRange;
        private Label _capAutoStart, _capEnable, _capCheckTime;
        private Label _capMetric, _capChartRange;
        private TextBox _txtDataDir;
        private NumericUpDown _numInterval;
        private CheckBox _chkAutoStart, _chkCheck;
        private ComboBox _cmbLang, _cmbCheckHour, _cmbRange;
        private Button _btnNow, _btnRefresh, _btnExportCsv, _btnExportReport, _btnOpenFolder, _btnChangeDir, _btnCheckNow;
        private Button _btnChartReset, _btnZoomIn, _btnZoomOut, _btnPan, _btnBoxZoom, _btnCursor;

        private GroupBox _grpGeneral, _grpCheck, _grpData;

        private ChartPanel _chart;
        private ComboBox _cmbMetric, _cmbChartRange;
        private Label _lblChartHint;
        private DataGridView _grid;

        private bool _exiting;
        private bool _balloonShown;
        private bool _applyingLanguage;
        private bool _syncingCharts;
        private bool _compact;
        private int _chartMode;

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

        // 图表数据：短范围用尾读缓存；30 天/全部按需加载并缓存，避免每分钟全量扫盘
        private List<Sample> _tail = new List<Sample>();
        private List<Sample> _longData;
        private int _longRange = -1;
        private DateTime _longLoaded = DateTime.MinValue;
        private long _longLength = -1;

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "BatteryWatch";
        private const string RepoUrl = "https://github.com/cen1344/BatteryWatch";

        public MainForm(bool startMinimized)
        {
            Text = Lang.T("app.title");
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(245, 246, 248);
            Icon = TrayIconFactory.Create();

            ApplyScreenSize();
            BuildMenu();
            BuildUi();
            BuildStatusBar();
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
            int w = Math.Min(1120, Math.Max(760, wa.Width - 120));
            int h = Math.Min(860, Math.Max(560, wa.Height - 100));
            Size = new Size(w, h);

            int minW = Math.Min(940, Math.Max(680, wa.Width - 80));
            int minH = Math.Min(640, Math.Max(500, wa.Height - 120));
            MinimumSize = new Size(minW, minH);
        }

        // ---------------- 菜单栏 ----------------

        private void BuildMenu()
        {
            _menu = new MenuStrip();
            _menu.BackColor = Color.White;
            _menu.RenderMode = ToolStripRenderMode.System;

            _mFile = new ToolStripMenuItem();
            _mData = new ToolStripMenuItem();
            _mSettings = new ToolStripMenuItem();
            _mHelp = new ToolStripMenuItem();

            _miNow = new ToolStripMenuItem("", null, delegate { TakeSample(true); });
            _miRefresh = new ToolStripMenuItem("", null, delegate { ReloadAll(); });
            _miCheck = new ToolStripMenuItem("", null, delegate { RunCheck(true); });
            _miCsv = new ToolStripMenuItem("", null, delegate { ExportCsv(); });
            _miReport = new ToolStripMenuItem("", null, delegate { ExportReport(); });
            _miFolder = new ToolStripMenuItem("", null, delegate { OpenFolder(); });
            _miExit = new ToolStripMenuItem("", null, delegate { ExitApp(); });
            _miChangeDir = new ToolStripMenuItem("", null, delegate { ChangeDataDir(); });
            _miAbout = new ToolStripMenuItem("", null, delegate { ShowAbout(); });

            _mFile.DropDownItems.Add(_miNow);
            _mFile.DropDownItems.Add(_miRefresh);
            _mFile.DropDownItems.Add(_miCheck);
            _mFile.DropDownItems.Add(new ToolStripSeparator());
            _mFile.DropDownItems.Add(_miExit);

            _mData.DropDownItems.Add(_miCsv);
            _mData.DropDownItems.Add(_miReport);
            _mData.DropDownItems.Add(new ToolStripSeparator());
            _mData.DropDownItems.Add(_miFolder);

            _mSettings.DropDownItems.Add(_miChangeDir);

            _mHelp.DropDownItems.Add(_miAbout);

            _menu.Items.AddRange(new ToolStripItem[] { _mFile, _mData, _mSettings, _mHelp });
            Controls.Add(_menu);
        }

        // ---------------- 主界面 ----------------

        private void BuildUi()
        {
            // 三行：统计 / 双图表(58%) / 记录表(42%)；设置与操作栏改为直接停靠在窗体底部，
            // 避免 TableLayoutPanel 的 AutoSize 行在测量换行时留出空白。
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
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

            // ---- 单张大图（指标/范围工具条）----
            Panel chartHost = new Panel();
            chartHost.Dock = DockStyle.Fill;
            chartHost.Padding = new Padding(10, 6, 10, 3);
            chartHost.BackColor = Color.FromArgb(245, 246, 248);
            root.Controls.Add(chartHost, 0, 1);

            TableLayoutPanel chartLayout = new TableLayoutPanel();
            chartLayout.Dock = DockStyle.Fill;
            chartLayout.ColumnCount = 1;
            chartLayout.RowCount = 2;
            chartLayout.BackColor = Color.FromArgb(245, 246, 248);
            chartLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            chartLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            chartHost.Controls.Add(chartLayout);

            _chart = new ChartPanel();
            _chart.Dock = DockStyle.Fill;
            _chart.Margin = new Padding(0, 2, 0, 0);
            _chart.MinimumSize = new Size(0, 120);
            chartLayout.Controls.Add(_chart, 0, 1);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.AutoSize = true;
            bar.WrapContents = true;
            bar.BackColor = Color.FromArgb(245, 246, 248);
            bar.Padding = new Padding(2, 0, 0, 2);
            bar.Margin = new Padding(0);
            chartLayout.Controls.Add(bar, 0, 0);

            _capMetric = MakeCaption("指标");
            _capMetric.Margin = new Padding(0, 5, 6, 0);
            bar.Controls.Add(_capMetric);

            _cmbMetric = MakeChartCombo(132);
            bar.Controls.Add(_cmbMetric);

            _capChartRange = MakeCaption("范围");
            _capChartRange.Margin = new Padding(10, 5, 6, 0);
            bar.Controls.Add(_capChartRange);

            _cmbChartRange = MakeChartCombo(112);
            bar.Controls.Add(_cmbChartRange);

            _lblChartHint = new Label();
            _lblChartHint.AutoSize = true;
            _lblChartHint.ForeColor = Color.FromArgb(160, 164, 170);
            _lblChartHint.Font = new Font("Microsoft YaHei UI", 7.5f);
            _lblChartHint.Margin = new Padding(12, 6, 0, 0);
            bar.Controls.Add(_lblChartHint);

            _btnZoomOut = MakeChartToolButton(30);
            _btnZoomOut.Text = "−";
            _btnZoomOut.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _btnZoomOut.Click += delegate { _chart.ZoomCenter(1.25); };
            bar.Controls.Add(_btnZoomOut);

            _btnZoomIn = MakeChartToolButton(30);
            _btnZoomIn.Text = "+";
            _btnZoomIn.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _btnZoomIn.Click += delegate { _chart.ZoomCenter(0.8); };
            bar.Controls.Add(_btnZoomIn);

            _btnPan = MakeChartToolButton(56);
            _btnPan.Click += delegate { SetChartMode(0); };
            bar.Controls.Add(_btnPan);

            _btnBoxZoom = MakeChartToolButton(64);
            _btnBoxZoom.Click += delegate { SetChartMode(1); };
            bar.Controls.Add(_btnBoxZoom);

            _btnCursor = MakeChartToolButton(64);
            _btnCursor.Click += delegate { SetChartMode(2); };
            bar.Controls.Add(_btnCursor);

            _btnChartReset = MakeChartToolButton(72);
            _btnChartReset.Click += delegate { _chart.ResetView(); };
            bar.Controls.Add(_btnChartReset);

            _cmbMetric.SelectedIndexChanged += delegate { ChartSelectionChanged(); };
            _cmbChartRange.SelectedIndexChanged += delegate { ChartSelectionChanged(); };

            // ---- 记录表 ----
            Panel gridHost = new Panel();
            gridHost.Dock = DockStyle.Fill;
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
            AddColumn("t", 150, 122);
            AddColumn("pct", 55, 48);
            AddColumn("st", 80, 72);
            AddColumn("rem", 78, 66);
            AddColumn("full", 78, 66);
            AddColumn("rate", 74, 62);
            AddColumn("volt", 70, 60);
            AddColumn("temp", 64, 56);
            AddColumn("health", 70, 62);
            gridHost.Controls.Add(_grid);

            // ---- 设置区：标签在上、控件在下，三组对齐，不再靠换行挤宽度 ----
            TableLayoutPanel settingsTable = new TableLayoutPanel();
            settingsTable.Dock = DockStyle.Bottom;
            settingsTable.AutoSize = true;
            settingsTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            settingsTable.ColumnCount = 3;
            settingsTable.RowCount = 1;
            settingsTable.Padding = new Padding(10, 6, 10, 2);
            settingsTable.BackColor = Color.White;
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34f));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22f));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
            settingsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 70f));
            Controls.Add(settingsTable);

            _grpGeneral = MakeGroup("常规");
            _grpGeneral.Dock = DockStyle.Fill;
            _grpGeneral.Margin = new Padding(0, 0, 8, 4);
            TableLayoutPanel g1 = MakeFieldGrid(3, new float[] { 34f, 28f, 38f });
            _grpGeneral.Controls.Add(g1);
            settingsTable.Controls.Add(_grpGeneral, 0, 0);

            _lblInterval = MakeFieldCaption("采样间隔(秒)");
            g1.Controls.Add(_lblInterval, 0, 0);
            _numInterval = new NumericUpDown();
            _numInterval.Minimum = 5;
            _numInterval.Maximum = 3600;
            _numInterval.Value = Math.Max(5, Math.Min(3600, Config.Current.IntervalSeconds));
            _numInterval.Width = 62;
            _numInterval.Margin = new Padding(0, 2, 8, 0);
            _numInterval.ValueChanged += IntervalChanged;
            g1.Controls.Add(_numInterval, 0, 1);

            _capAutoStart = MakeFieldCaption("开机自启");
            _capAutoStart.Cursor = Cursors.Hand;
            g1.Controls.Add(_capAutoStart, 1, 0);
            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "";
            _chkAutoStart.AutoSize = false;
            _chkAutoStart.Width = 20;
            _chkAutoStart.Margin = new Padding(2, 4, 0, 0);
            _chkAutoStart.Checked = IsAutoStart();
            _chkAutoStart.CheckedChanged += AutoStartChanged;
            _capAutoStart.Click += delegate { _chkAutoStart.Checked = !_chkAutoStart.Checked; };
            g1.Controls.Add(_chkAutoStart, 1, 1);

            _capLang = MakeFieldCaption("语言");
            g1.Controls.Add(_capLang, 2, 0);
            _cmbLang = new ComboBox();
            _cmbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLang.Width = 92;
            _cmbLang.Margin = new Padding(0, 2, 0, 0);
            _cmbLang.Items.Add("中文");
            _cmbLang.Items.Add("English");
            _cmbLang.SelectedIndex = Config.Current.Language == 1 ? 1 : 0;
            _cmbLang.SelectedIndexChanged += LanguageChanged;
            g1.Controls.Add(_cmbLang, 2, 1);

            _grpCheck = MakeGroup("每日体检");
            _grpCheck.Dock = DockStyle.Fill;
            _grpCheck.Margin = new Padding(0, 0, 8, 4);
            TableLayoutPanel g2 = MakeFieldGrid(2, new float[] { 34f, 66f });
            _grpCheck.Controls.Add(g2);
            settingsTable.Controls.Add(_grpCheck, 1, 0);

            _capEnable = MakeFieldCaption("启用");
            g2.Controls.Add(_capEnable, 0, 0);
            _chkCheck = new CheckBox();
            _chkCheck.Text = "";
            _chkCheck.AutoSize = false;
            _chkCheck.Width = 20;
            _chkCheck.Margin = new Padding(2, 4, 0, 0);
            _chkCheck.Checked = Config.Current.CheckEnabled;
            _chkCheck.CheckedChanged += CheckEnabledChanged;
            _capEnable.Click += delegate { _chkCheck.Checked = !_chkCheck.Checked; };
            g2.Controls.Add(_chkCheck, 0, 1);

            _capCheckTime = MakeFieldCaption("体检时刻");
            g2.Controls.Add(_capCheckTime, 1, 0);
            _cmbCheckHour = new ComboBox();
            _cmbCheckHour.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbCheckHour.Width = 76;
            _cmbCheckHour.Margin = new Padding(0, 2, 0, 0);
            for (int hh = 0; hh < 24; hh++) _cmbCheckHour.Items.Add(hh.ToString("00", CultureInfo.InvariantCulture) + ":00");
            _cmbCheckHour.SelectedIndex = Math.Max(0, Math.Min(23, Config.Current.CheckHour));
            _cmbCheckHour.SelectedIndexChanged += CheckHourChanged;
            _cmbCheckHour.Enabled = Config.Current.CheckEnabled;
            g2.Controls.Add(_cmbCheckHour, 1, 1);

            _grpData = MakeGroup("数据");
            _grpData.Dock = DockStyle.Fill;
            _grpData.Margin = new Padding(0, 0, 0, 4);
            TableLayoutPanel g3 = MakeFieldGrid(2, null);
            g3.ColumnStyles[0].SizeType = SizeType.Percent;
            g3.ColumnStyles[0].Width = 100f;
            g3.ColumnStyles[1].SizeType = SizeType.Absolute;
            g3.ColumnStyles[1].Width = 108f;
            _grpData.Controls.Add(g3);
            settingsTable.Controls.Add(_grpData, 2, 0);

            _lblDataDirTitle = MakeFieldCaption("数据目录");
            g3.Controls.Add(_lblDataDirTitle, 0, 0);
            g3.SetColumnSpan(_lblDataDirTitle, 2);

            _txtDataDir = new TextBox();
            _txtDataDir.ReadOnly = true;
            _txtDataDir.Dock = DockStyle.Fill;
            _txtDataDir.BackColor = Color.White;
            _txtDataDir.ForeColor = Color.FromArgb(90, 96, 104);
            _txtDataDir.Margin = new Padding(0, 3, 8, 0);
            g3.Controls.Add(_txtDataDir, 0, 1);

            _btnChangeDir = MakeButton(80, 26);
            _btnChangeDir.Dock = DockStyle.Fill;
            _btnChangeDir.Margin = new Padding(0, 1, 0, 0);
            _btnChangeDir.Click += delegate { ChangeDataDir(); };
            g3.Controls.Add(_btnChangeDir, 1, 1);

            // ---- 操作行（停靠底部）----
            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Bottom;
            row2.AutoSize = true;
            row2.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row2.WrapContents = true;
            row2.Padding = new Padding(10, 4, 10, 8);
            row2.Margin = new Padding(0);
            row2.BackColor = Color.White;
            Controls.Add(row2);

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
            _capRange.Margin = new Padding(8, 8, 6, 0);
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

            _tip = new ToolTip();
            _tip.AutoPopDelay = 8000;

            // Fill 的根表格必须在 z-order 最前，停靠布局才会最后给它分配“剩余区域”，
            // 否则底部栏会和表格重叠或留出空白。
            root.BringToFront();
        }

        private void BuildStatusBar()
        {
            _status = new StatusStrip();
            _status.BackColor = Color.White;
            _status.SizingGrip = false;

            _stCount = new ToolStripStatusLabel();
            _stCount.ForeColor = Color.FromArgb(90, 96, 104);
            _stCount.Margin = new Padding(4, 3, 16, 2);

            _stMsg = new ToolStripStatusLabel();
            _stMsg.Spring = true;
            _stMsg.TextAlign = ContentAlignment.MiddleLeft;
            _stMsg.ForeColor = Color.FromArgb(130, 136, 144);

            _stCheck = new ToolStripStatusLabel();
            _stCheck.ForeColor = Color.FromArgb(130, 136, 144);
            _stCheck.Margin = new Padding(8, 3, 4, 2);

            _status.Items.Add(_stCount);
            _status.Items.Add(_stMsg);
            _status.Items.Add(_stCheck);
            Controls.Add(_status);
        }

        private static GroupBox MakeGroup(string title)
        {
            GroupBox g = new GroupBox();
            g.Text = title;
            g.MinimumSize = new Size(0, 64);
            g.Margin = new Padding(0, 0, 8, 4);
            g.BackColor = Color.White;
            return g;
        }

        /// <summary>设置分组内部的“标题行 + 控件行”两列表格，控件不会因宽度不够被裁掉。</summary>
        private static TableLayoutPanel MakeFieldGrid(int cols, float[] percents)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.Padding = new Padding(10, 3, 10, 5);
            t.ColumnCount = cols;
            t.RowCount = 2;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 18f));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < cols; i++)
            {
                float w = percents != null && i < percents.Length ? percents[i] : 100f / cols;
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, w));
            }
            t.BackColor = Color.White;
            return t;
        }

        private static Label MakeFieldCaption(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Dock = DockStyle.Fill;
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.BottomLeft;
            l.ForeColor = Color.FromArgb(120, 126, 134);
            l.Font = new Font("Microsoft YaHei UI", 8.25f);
            l.Margin = new Padding(0, 0, 6, 2);
            return l;
        }

        private static ComboBox MakeChartCombo(int width)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Width = width;
            c.Margin = new Padding(0, 1, 0, 0);
            return c;
        }

        private static Button MakeChartToolButton(int width)
        {
            Button b = new Button();
            b.Width = width;
            b.Height = 24;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(214, 218, 224);
            b.BackColor = Color.White;
            b.Font = new Font("Microsoft YaHei UI", 8.25f);
            b.Margin = new Padding(2, 1, 2, 1);
            return b;
        }

        private void SetChartMode(int mode)
        {
            _chartMode = mode;
            if (_chart != null) _chart.SetToolMode(mode);
            UpdateChartToolButtons();
        }

        private void UpdateChartToolButtons()
        {
            if (_btnPan == null) return;
            Button[] buttons = new Button[] { _btnPan, _btnBoxZoom, _btnCursor };
            for (int i = 0; i < buttons.Length; i++)
            {
                bool active = i == _chartMode;
                buttons[i].BackColor = active ? Color.FromArgb(214, 240, 236) : Color.White;
                buttons[i].FlatAppearance.BorderColor = active
                    ? Color.FromArgb(0, 150, 136)
                    : Color.FromArgb(214, 218, 224);
            }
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

        private void AddColumn(string name, float weight, int minWidth)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.Name = name;
            c.FillWeight = weight;
            c.MinimumWidth = minWidth;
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
        }

        /// <summary>状态栏瞬时消息（保存成功、写入失败、复制图表等）。</summary>
        public void ShowTransient(string text)
        {
            if (_stMsg != null) _stMsg.Text = text;
        }

        // ---------------- 语言 ----------------

        private void ApplyLanguage()
        {
            _applyingLanguage = true;

            Text = Lang.T("app.title");

            _mFile.Text = Lang.T("menu.file");
            _mData.Text = Lang.T("menu.data");
            _mSettings.Text = Lang.T("menu.settings");
            _mHelp.Text = Lang.T("menu.help");
            _miNow.Text = Lang.T("btn.now");
            _miRefresh.Text = Lang.T("btn.refresh");
            _miCheck.Text = Lang.T("btn.checkNow");
            _miCsv.Text = Lang.T("tray.exportCsv");
            _miReport.Text = Lang.T("tray.exportReport");
            _miFolder.Text = Lang.T("btn.openFolder");
            _miExit.Text = Lang.T("tray.exit");
            _miChangeDir.Text = Lang.T("btn.changeDir");
            _miAbout.Text = Lang.T("menu.about");

            _capPercent.Text = Lang.T("stat.percent");
            _capState.Text = Lang.T("stat.state");
            _capPower.Text = Lang.T("stat.power");
            _capCap.Text = Lang.T("stat.cap");
            _capTemp.Text = Lang.T("stat.temp");
            _capEta.Text = Lang.T("stat.eta");

            _grpGeneral.Text = Lang.T("group.general");
            _grpCheck.Text = Lang.T("group.check");
            _grpData.Text = Lang.T("group.data");

            _lblInterval.Text = Lang.T("lbl.interval");
            _capAutoStart.Text = Lang.T("lbl.autostart");
            _capLang.Text = Lang.T("lbl.lang");
            _capEnable.Text = Lang.T("lbl.enable");
            _capCheckTime.Text = Lang.T("lbl.checkTime");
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
            SyncChartCombos();
            UpdateDataDirLabel();
            UpdateCheckStatus();
            BuildTrayMenu();

            _lblChartHint.Text = Lang.T("chart.hint");
            _capMetric.Text = Lang.T("chart.metric");
            _capChartRange.Text = Lang.T("chart.range");
            _btnChartReset.Text = Lang.T("chart.reset");
            _btnPan.Text = Lang.T("chart.toolPan");
            _btnBoxZoom.Text = Lang.T("chart.toolBox");
            _btnCursor.Text = Lang.T("chart.toolCursor");
            UpdateChartToolButtons();
            _chart.RefreshTexts();
            if (_tip != null)
            {
                _tip.SetToolTip(_cmbMetric, Lang.T("chart.tipMetric"));
                _tip.SetToolTip(_cmbChartRange, Lang.T("chart.tipRange"));
                _tip.SetToolTip(_cmbCheckHour, Lang.T("lbl.checkTime"));
                _tip.SetToolTip(_btnZoomIn, Lang.T("chart.toolZoomIn"));
                _tip.SetToolTip(_btnZoomOut, Lang.T("chart.toolZoomOut"));
                _tip.SetToolTip(_btnPan, Lang.T("chart.toolPan"));
                _tip.SetToolTip(_btnBoxZoom, Lang.T("chart.toolBox"));
                _tip.SetToolTip(_btnCursor, Lang.T("chart.toolCursor"));
                _tip.SetToolTip(_btnChartReset, Lang.T("chart.reset"));
            }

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

        private void SyncChartCombos()
        {
            _syncingCharts = true;
            string[] metrics = new string[]
            {
                Lang.T("metric.pct"), Lang.T("metric.power"), Lang.T("metric.volt"),
                Lang.T("metric.full"), Lang.T("metric.left"), Lang.T("metric.temp")
            };
            string[] ranges = new string[]
            {
                Lang.T("range.h6"), Lang.T("range.h24"), Lang.T("range.h7"),
                Lang.T("range.h30"), Lang.T("range.all")
            };

            int m = Config.Current.Chart1Metric;
            int r = Config.Current.Chart1Range;
            if (m < 0 || m >= metrics.Length) m = 0;
            if (r < 0 || r >= ranges.Length) r = 1;

            _syncingCharts = true;
            _cmbMetric.BeginUpdate();
            _cmbMetric.Items.Clear();
            _cmbMetric.Items.AddRange(metrics);
            _cmbMetric.SelectedIndex = m;
            _cmbMetric.EndUpdate();

            _cmbChartRange.BeginUpdate();
            _cmbChartRange.Items.Clear();
            _cmbChartRange.Items.AddRange(ranges);
            _cmbChartRange.SelectedIndex = r;
            _cmbChartRange.EndUpdate();
            _syncingCharts = false;
        }

        private void ChartSelectionChanged()
        {
            if (_applyingLanguage || _syncingCharts) return;

            int m = _cmbMetric.SelectedIndex;
            int r = _cmbChartRange.SelectedIndex;
            Config.Current.Chart1Metric = m;
            Config.Current.Chart1Range = r;
            Config.Current.Save();
            _chart.ResetView();
            UpdateCharts(true);
        }

        private void UpdateDataDirLabel()
        {
            _txtDataDir.Text = Config.Current.DataDir;
            if (_tip != null) _tip.SetToolTip(_txtDataDir, Config.Current.DataDir);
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
                    ShowTransient(msg.Replace("\r\n", " "));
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

            if (manual && Visible) ShowTransient(Lang.F("footer.saved", s.Time.ToString("HH:mm:ss")));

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
            bool enough;
            List<string> reasons = AnalyseAnomaly(recent, out enough);

            if (!enough)
            {
                _anomaly = false;
                _anomalyText = Lang.T("anomaly.noData");
            }
            else
            {
                _anomaly = reasons.Count > 0;
                _anomalyText = _anomaly ? string.Join("；", reasons.ToArray()) : Lang.T("anomaly.none");
            }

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
                string body = !enough ? Lang.T("anomaly.noData")
                    : _anomaly ? Lang.F("balloon.anomaly", _anomalyText)
                    : Lang.T("balloon.ok");
                _tray.ShowBalloonTip(6000, Lang.T("balloon.checkTitle"), body,
                    _anomaly ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }

            UpdateCheckStatus();
            if (Visible && WindowState != FormWindowState.Minimized) RefreshView(true);
        }

        /// <summary>
        /// 体检规则（v1.3 改为中位数鲁棒基线，避免单次 WMI 抖动误报）：
        /// 近 24h 满充容量中位数健康度 &lt; 70%；15 分钟内跳变 ≥ 8%；
        /// 24h 容量基线（前 12h 中位数，数据短时取最大值）较近 6h 中位数下降 &gt; 设计 5%；
        /// 至少 3 个温度点且峰值 ≥45℃ 或 &lt;0℃。样本不足时 enough=false。
        /// </summary>
        private static List<string> AnalyseAnomaly(List<Sample> list, out bool enough)
        {
            List<string> reasons = new List<string>();
            enough = list.Count >= 5;
            if (list.Count == 0) return reasons;

            Sample last = list[list.Count - 1];
            int design = last.Design > 0 ? last.Design : Config.Current.DesignCapacity;

            // ---- 健康度：近 24h 有效满充容量的中位数 ----
            DateTime dayAgo = last.Time.AddHours(-24);
            List<double> fcc24 = new List<double>();
            List<double> fccLatest6 = new List<double>();
            List<double> fccEarly = new List<double>();
            List<double> temps = new List<double>();

            DateTime sixAgo = last.Time.AddHours(-6);
            DateTime twelveAgo = last.Time.AddHours(-12);
            double maxFull24 = 0;

            for (int i = 0; i < list.Count; i++)
            {
                Sample s = list[i];
                if (s.Time >= dayAgo && s.Full > 0)
                {
                    fcc24.Add(s.Full);
                    if (s.Full > maxFull24) maxFull24 = s.Full;
                    if (s.Time >= sixAgo) fccLatest6.Add(s.Full);
                    if (s.Time < twelveAgo) fccEarly.Add(s.Full);
                }
                if (s.HasTemp) temps.Add(s.TempC);
            }

            double healthFcc = fcc24.Count >= 5 ? Median(fcc24) : last.Full;
            double health = (healthFcc > 0 && design > 0) ? healthFcc * 100.0 / design : 0;
            if (health > 0 && health < 70) reasons.Add(Lang.F("anomaly.health", health));

            // ---- 电量跳变 ----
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

            // ---- 容量下降：近期中位数 vs 稳健基线 ----
            if (fccLatest6.Count >= 3)
            {
                double latestMed = Median(fccLatest6);
                double baseline;
                if (fccEarly.Count >= 5)
                    baseline = Median(fccEarly);
                else
                    baseline = maxFull24;   // 记录不足 12h 时沿用最大值基线
                if (baseline > 0 && latestMed > 0)
                {
                    double drop = (baseline - latestMed) / 1000.0;
                    if (drop > design * 0.05 / 1000.0)
                        reasons.Add(Lang.F("anomaly.drop", drop));
                }
            }

            // ---- 温度（至少 3 个点，避免单次误读）----
            if (temps.Count >= 3)
            {
                double maxT = double.MinValue;
                double minT = double.MaxValue;
                for (int i = 0; i < temps.Count; i++)
                {
                    if (temps[i] > maxT) maxT = temps[i];
                    if (temps[i] < minT) minT = temps[i];
                }
                if (maxT >= 45 || minT < 0)
                    reasons.Add(Lang.F("anomaly.temp", maxT >= 45 ? maxT : minT));
            }

            return reasons;
        }

        private static double Median(List<double> values)
        {
            if (values == null || values.Count == 0) return 0;
            List<double> copy = new List<double>(values);
            copy.Sort();
            int n = copy.Count;
            if (n % 2 == 1) return copy[n / 2];
            return (copy[n / 2 - 1] + copy[n / 2]) / 2.0;
        }

        private void UpdateCheckStatus()
        {
            if (_stCheck == null) return;
            string date = Config.Current.LastCheck;
            if (string.IsNullOrEmpty(date))
            {
                _stCheck.Text = Lang.T("status.never");
                _stCheck.ToolTipText = "";
                _stCheck.ForeColor = Color.FromArgb(150, 154, 160);
                return;
            }
            if (_anomaly)
            {
                string text = Lang.F("status.checkWarn", date, _anomalyText);
                _stCheck.ToolTipText = _anomalyText;
                if (text.Length > 90) text = text.Substring(0, 90) + "…";
                _stCheck.Text = text;
                _stCheck.ForeColor = Color.FromArgb(200, 60, 55);
            }
            else
            {
                _stCheck.Text = Lang.F("status.checkOk", date);
                _stCheck.ToolTipText = "";
                _stCheck.ForeColor = Color.FromArgb(0, 140, 110);
            }
        }

        // ---------------- 视图刷新 ----------------

        private void ReloadAll()
        {
            _longData = null;
            _longRange = -1;
            RefreshView(true);
        }

        /// <summary>
        /// 只读文件尾部（约 1.5 MB）刷新曲线与表格；行数/最新时间没变就不重建表格。
        /// 长周期图表按需加载，5 分钟内或文件长度未变时用缓存，不重复扫盘。
        /// </summary>
        private void RefreshView(bool force)
        {
            _tail = Store.LoadTail(20000, 1500000);
            UpdateCharts(force);

            int rows = Store.RowCount();
            string top = _tail.Count > 0 ? _tail[_tail.Count - 1].Time.Ticks.ToString(CultureInfo.InvariantCulture) : "";
            if (force || rows != _renderedRows || top != _renderedTop)
            {
                RebuildGrid(_tail);
                _renderedRows = rows;
                _renderedTop = top;
            }
            if (_stCount != null)
                _stCount.Text = Lang.F("footer.count", rows);
        }

        private double ChartRangeHours(int rangeIndex)
        {
            switch (rangeIndex)
            {
                case 0: return 6;
                case 1: return 24;
                case 2: return 24 * 7;
                case 3: return 24 * 30;
                default: return -1;   // 全部
            }
        }

        private void UpdateCharts(bool forceLong)
        {
            if (_chart == null) return;

            int metric = Config.Current.Chart1Metric;
            int rangeIdx = Config.Current.Chart1Range;
            double hours = ChartRangeHours(rangeIdx);

            DateTime tailStart = _tail.Count > 0 ? _tail[0].Time : DateTime.MaxValue;
            DateTime tailEnd = _tail.Count > 0 ? _tail[_tail.Count - 1].Time : DateTime.MinValue;

            List<Sample> src = _tail;
            bool needLong = hours < 0
                || (tailEnd != DateTime.MinValue && tailStart > tailEnd.AddHours(-hours));
            if (needLong)
                src = LoadLongData(rangeIdx, hours, forceLong);

            _chart.SetData(src, metric, hours);
        }

        private List<Sample> LoadLongData(int rangeIdx, double hours, bool force)
        {
            long len = -1;
            try
            {
                FileInfo fi = new FileInfo(Config.CsvPath);
                if (fi.Exists) len = fi.Length;
            }
            catch { }

            bool stale = force
                || _longData == null
                || _longRange != rangeIdx
                || _longLength != len
                || (DateTime.Now - _longLoaded).TotalMinutes > 5;

            if (stale)
            {
                DateTime from = hours < 0 ? DateTime.MinValue : DateTime.Now.AddHours(-hours);
                int cap = hours < 0 ? 200000 : 100000;
                _longData = Store.LoadSince(from, cap);
                _longRange = rangeIdx;
                _longLoaded = DateTime.Now;
                _longLength = len;
            }
            return _longData;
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
                _iconBucket = -2;
                if (_lastPercent >= 0 && _tray != null)
                {
                    Sample fake = new Sample();
                    fake.Percent = _lastPercent;
                    fake.Charging = _prev != null && _prev.Charging;
                    UpdateTray(fake);
                }
            }
            UpdateCheckStatus();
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
                _longData = null;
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

        // ---------------- 关于 ----------------

        private void ShowAbout()
        {
            Form dlg = new Form();
            dlg.Text = Lang.T("menu.about");
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.MaximizeBox = false;
            dlg.MinimizeBox = false;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.ClientSize = new Size(400, 230);
            dlg.Font = Font;

            Label name = new Label();
            name.Text = "BatteryWatch  v" + Report.Version;
            name.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            name.AutoSize = true;
            name.Location = new Point(18, 16);
            dlg.Controls.Add(name);

            Label body = new Label();
            body.Text = Lang.T("about.body");
            body.AutoSize = false;
            body.Size = new Size(364, 96);
            body.Location = new Point(18, 48);
            body.ForeColor = Color.FromArgb(70, 76, 84);
            dlg.Controls.Add(body);

            LinkLabel link = new LinkLabel();
            link.Text = RepoUrl;
            link.AutoSize = true;
            link.Location = new Point(18, 150);
            link.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start(RepoUrl); }
                catch { }
            };
            dlg.Controls.Add(link);

            Button ok = new Button();
            ok.Text = Lang.T("about.ok");
            ok.Size = new Size(88, 28);
            ok.Location = new Point(294, 188);
            ok.DialogResult = DialogResult.OK;
            dlg.Controls.Add(ok);
            dlg.AcceptButton = ok;

            dlg.ShowDialog(this);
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
