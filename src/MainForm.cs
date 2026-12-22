using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatteryWatch
{
    internal sealed class MainForm : Form
    {
        private System.Windows.Forms.Timer _timer;
        private NotifyIcon _tray;
        private ChartPanel _chart;
        private DataGridView _grid;

        private Label _capPercent, _capState, _capPower, _capCap, _capEta;
        private Label _lblPercent, _lblState, _lblPower, _lblCap, _lblEta;
        private Label _lblInterval, _lblDataDirTitle, _lblFooter;
        private NumericUpDown _numInterval;
        private CheckBox _chkAutoStart;
        private ComboBox _cmbLang;
        private Button _btnNow, _btnRefresh, _btnExportCsv, _btnExportReport, _btnOpenFolder, _btnChangeDir;
        private bool _exiting;
        private bool _balloonShown;
        private bool _applyingLanguage;

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "BatteryWatch";

        public MainForm(bool startMinimized)
        {
            Text = Lang.T("app.title");
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1000, 740);
            MinimumSize = new Size(880, 660);
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(245, 246, 248);
            Icon = TrayIconFactory.Create();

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

        // ---------------- 界面 ----------------

        private void BuildUi()
        {
            // 用四行网格排版：状态栏 / 图表 / 记录表 / 底部操作栏，避免多个 Dock 互相压盖
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 190f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88f));
            root.BackColor = Color.FromArgb(245, 246, 248);
            Controls.Add(root);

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
            stats.Padding = new Padding(14, 10, 14, 8);
            stats.ColumnCount = 5;
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27f));
            stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 21f));
            stats.RowCount = 2;
            stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            top.Controls.Add(stats);

            _lblPercent = AddStat(stats, 0, out _capPercent, "—");
            _lblPercent.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            _lblPercent.ForeColor = Color.FromArgb(0, 130, 115);
            _lblState = AddStat(stats, 1, out _capState, "—");
            _lblPower = AddStat(stats, 2, out _capPower, "—");
            _lblCap = AddStat(stats, 3, out _capCap, "—");
            _lblEta = AddStat(stats, 4, out _capEta, "—");

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Fill;
            bottom.Margin = new Padding(0);
            bottom.BackColor = Color.White;
            bottom.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(228, 231, 235)))
                    e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0);
            };
            root.Controls.Add(bottom, 0, 3);

            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Top;
            row1.Height = 42;
            row1.Padding = new Padding(10, 9, 10, 0);
            row1.WrapContents = false;
            row1.BackColor = Color.White;

            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.Padding = new Padding(10, 4, 10, 6);
            row2.WrapContents = false;
            row2.BackColor = Color.White;

            // 后加的控件先停靠：row1 先贴顶占 42px，row2 再填满剩余高度
            bottom.Controls.Add(row2);
            bottom.Controls.Add(row1);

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
            _chkAutoStart.Margin = new Padding(0, 5, 16, 0);
            _chkAutoStart.Checked = IsAutoStart();
            _chkAutoStart.CheckedChanged += AutoStartChanged;
            row1.Controls.Add(_chkAutoStart);

            Label langCaption = MakeCaption("语言");
            _capLang = langCaption;
            row1.Controls.Add(langCaption);

            _cmbLang = new ComboBox();
            _cmbLang.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbLang.Width = 92;
            _cmbLang.Margin = new Padding(0, 2, 16, 0);
            _cmbLang.Items.Add("中文");
            _cmbLang.Items.Add("English");
            _cmbLang.SelectedIndex = Config.Current.Language == 1 ? 1 : 0;
            _cmbLang.SelectedIndexChanged += LanguageChanged;
            row1.Controls.Add(_cmbLang);

            _lblDataDirTitle = MakeCaption("数据目录");
            row1.Controls.Add(_lblDataDirTitle);

            _lblDataDir = new Label();
            _lblDataDir.AutoSize = false;
            _lblDataDir.AutoEllipsis = true;
            _lblDataDir.Size = new Size(300, 24);
            _lblDataDir.TextAlign = ContentAlignment.MiddleLeft;
            _lblDataDir.ForeColor = Color.FromArgb(90, 96, 104);
            _lblDataDir.Margin = new Padding(0, 3, 6, 0);
            row1.Controls.Add(_lblDataDir);

            ToolTip tip = new ToolTip();
            tip.SetToolTip(_lblDataDir, Config.Current.DataDir);

            _btnChangeDir = MakeButton(92, 28);
            _btnChangeDir.Margin = new Padding(0, 1, 0, 0);
            _btnChangeDir.Click += delegate { ChangeDataDir(); };
            row1.Controls.Add(_btnChangeDir);

            _btnNow = MakeButton(96, 30);
            _btnNow.Click += delegate { TakeSample(true); };
            row2.Controls.Add(_btnNow);

            _btnRefresh = MakeButton(72, 30);
            _btnRefresh.Click += delegate { ReloadAll(); };
            row2.Controls.Add(_btnRefresh);

            _btnExportCsv = MakeButton(104, 30);
            _btnExportCsv.Click += delegate { ExportCsv(); };
            row2.Controls.Add(_btnExportCsv);

            _btnExportReport = MakeButton(100, 30);
            _btnExportReport.BackColor = Color.FromArgb(0, 150, 136);
            _btnExportReport.ForeColor = Color.White;
            _btnExportReport.FlatStyle = FlatStyle.Flat;
            _btnExportReport.FlatAppearance.BorderSize = 0;
            _btnExportReport.Click += delegate { ExportReport(); };
            row2.Controls.Add(_btnExportReport);

            _btnOpenFolder = MakeButton(88, 30);
            _btnOpenFolder.Click += delegate { OpenFolder(); };
            row2.Controls.Add(_btnOpenFolder);

            _lblFooter = new Label();
            _lblFooter.AutoSize = true;
            _lblFooter.ForeColor = Color.FromArgb(130, 136, 144);
            _lblFooter.Margin = new Padding(8, 8, 0, 0);
            row2.Controls.Add(_lblFooter);

            Panel gridHost = new Panel();
            gridHost.Dock = DockStyle.Fill;
            gridHost.Margin = new Padding(0);
            gridHost.Padding = new Padding(10, 6, 10, 6);
            gridHost.BackColor = Color.FromArgb(245, 246, 248);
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
            _grid.ColumnHeadersHeight = 30;
            _grid.RowTemplate.Height = 24;
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(243, 244, 246);
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(224, 242, 239);
            _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
            _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 250, 251);
            AddColumn("t", 130);
            AddColumn("pct", 55);
            AddColumn("st", 78);
            AddColumn("rem", 80);
            AddColumn("full", 80);
            AddColumn("rate", 75);
            AddColumn("volt", 70);
            AddColumn("health", 68);
            gridHost.Controls.Add(_grid);

            _chart = new ChartPanel();
            _chart.Dock = DockStyle.Fill;
            _chart.Margin = new Padding(0);
            root.Controls.Add(_chart, 0, 1);
        }

        // 语言标题控件需要单独引用以便切换
        private Label _capLang;
        private Label _lblDataDir;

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

        /// <summary>语言切换：所有可见文字在这里统一刷新。</summary>
        private void ApplyLanguage()
        {
            _applyingLanguage = true;

            Text = Lang.T("app.title");
            _capPercent.Text = Lang.T("stat.percent");
            _capState.Text = Lang.T("stat.state");
            _capPower.Text = Lang.T("stat.power");
            _capCap.Text = Lang.T("stat.cap");
            _capEta.Text = Lang.T("stat.eta");

            _lblInterval.Text = Lang.T("lbl.interval");
            _chkAutoStart.Text = Lang.T("lbl.autostart");
            _capLang.Text = Lang.T("lbl.lang");
            _lblDataDirTitle.Text = Lang.T("lbl.datadir");
            _btnChangeDir.Text = Lang.T("btn.changeDir");
            _btnNow.Text = Lang.T("btn.now");
            _btnRefresh.Text = Lang.T("btn.refresh");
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
            _grid.Columns["health"].HeaderText = Lang.T("col.health");

            UpdateDataDirLabel();
            BuildTrayMenu();
            _chart.Invalidate();

            _applyingLanguage = false;

            if (_lblPercent.Text != "—") ReloadAll();
        }

        private void UpdateDataDirLabel()
        {
            _lblDataDir.Text = Config.Current.DataDir;
            ToolTip t = new ToolTip();
            t.SetToolTip(_lblDataDir, Config.Current.DataDir);
        }

        // ---------------- 托盘 ----------------

        private void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = TrayIconFactory.Create();
            _tray.Text = "BatteryWatch";
            _tray.Visible = true;
            _tray.DoubleClick += delegate { RestoreWindow(); };
            BuildTrayMenu();
        }

        private void BuildTrayMenu()
        {
            if (_tray == null) return;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(Lang.T("tray.show"), null, delegate { RestoreWindow(); });
            menu.Items.Add(Lang.T("tray.now"), null, delegate { TakeSample(true); });
            menu.Items.Add("-");
            menu.Items.Add(Lang.T("tray.exportCsv"), null, delegate { ExportCsv(); });
            menu.Items.Add(Lang.T("tray.exportReport"), null, delegate { ExportReport(); });
            menu.Items.Add("-");
            menu.Items.Add(Lang.T("tray.exit"), null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
        }

        // ---------------- 采样 ----------------

        private void TimerTick(object sender, EventArgs e)
        {
            TakeSample(false);
        }

        private void TakeSample(bool manual)
        {
            Sample s = Battery.Read(Config.Current.DesignCapacity);
            Store.Append(s);
            UpdateStatLabels(s);
            UpdateTrayText(s);
            if (Visible && WindowState != FormWindowState.Minimized) ReloadAll();
            if (manual && Visible) _lblFooter.Text = Lang.F("footer.saved", s.Time.ToString("HH:mm:ss"));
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

        private void UpdateTrayText(Sample s)
        {
            string t = string.Format(CultureInfo.InvariantCulture, "{0}% · {1:0.0}W", s.Percent, s.Watts);
            if (_tray != null) _tray.Text = t;
        }

        private void ReloadAll()
        {
            List<Sample> data = Store.Load(20000);
            _chart.Data = data;
            _chart.Invalidate();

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
                    s.HealthPercent > 0 ? s.HealthPercent.ToString("0", CultureInfo.InvariantCulture) + "%" : "-");
            }
            _grid.ResumeLayout();

            _lblFooter.Text = Lang.F("footer.count", Store.CountLines());
        }

        // ---------------- 设置 ----------------

        private void IntervalChanged(object sender, EventArgs e)
        {
            Config.Current.IntervalSeconds = (int)_numInterval.Value;
            Config.Current.Save();
            _timer.Interval = Config.Current.IntervalSeconds * 1000;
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
                UpdateDataDirLabel();
                ReloadAll();
            }
        }

        // ---------------- 导出 ----------------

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
                    File.Copy(Config.CsvPath, dlg.FileName, true);
                    MessageBox.Show(Lang.F("msg.exported", Store.CountLines(), dlg.FileName), Lang.T("msg.title"));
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
                    Report.Generate(dlg.FileName);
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
            ReloadAll();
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
            ReloadAll();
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
                ShowInTaskbar = false;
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
            if (disposing && _tray != null) _tray.Visible = false;
            base.Dispose(disposing);
        }
    }
}
